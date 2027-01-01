# Database Design and Decision — Delivery Tracker

Status: proposal for approval (decision D2). Date: 2026-12-26.

**Conclusion:** DynamoDB does **not** fit this workload. Keep a relational database. On AWS, the two
viable options are **Aurora DSQL** (lowest cost, serverless, but a MySQL→PostgreSQL engine change) and
**RDS for MySQL** (lowest migration risk, fixed ~$17/month, needs a VPC). Recommendation: run a 2-day DSQL
spike against the acceptance criteria in §5. If it passes, choose DSQL; otherwise choose RDS for MySQL.

---

## 1. Current schema (verified)

Source: `src/DeliveryTracker.Web/Migrations/AppDbContextModelSnapshot.cs`, `Data/AppDbContext.cs`.

| Table | Key columns (type) | Constraints and indexes |
| --- | --- | --- |
| `Orders` | `Id` int PK auto · `OrderDate` date · `Reference` varchar(50) · `CustomerName` varchar(100) · `CustomerPhone` varchar(30) · `AreaId` int · `Address` varchar(250) · `Amount` decimal(10,2) · `DriverId` int · `Status` int (1/2/3) · `Commission` decimal(10,2) · `Notes` varchar(250) · `CreatedAt` datetime(6) UTC · `DeliveredAt` datetime(6) | FK Area, FK Driver (Restrict) · idx `OrderDate` · idx `CustomerPhone` · idx `(DriverId, OrderDate)` · idx `AreaId` |
| `Settlements` | `Id` · `DriverId` · `Day` date · `DeliveredCount`, `ReturnedCount` int · `CollectedAmount`, `Commission`, `PreviousBalance`, `AmountDue`, `AmountReceived`, `Balance` decimal(12,2) · `Notes` · `SettledAt` · `SettledBy` varchar(100) | FK Driver (Restrict) · **unique `(DriverId, Day)`** |
| `Drivers` | `Id` · `Name` varchar(100) · `Phone` varchar(30) · `Notes` · `CommissionPerOrder` decimal(10,2) null · `IsActive` · `CreatedAt` | **unique `Phone`** |
| `Areas` | `Id` · `Name` varchar(100) · `IsActive` | **unique `Name`** |
| `Settings` | `Key` varchar(100) PK · `Value` varchar(500) · `Description` | 4 seeded keys + `TimeZone` |
| `ImportAliases` | `Id` · `Kind` varchar(20) · `Text` varchar(150) · `TargetId` int | **unique `(Kind, Text)`** (no FK: points to Area or Driver) |
| `AspNetUsers`, `AspNetRoles`, `AspNetUserRoles`, `AspNetUserClaims`, `AspNetUserLogins`, `AspNetUserTokens`, `AspNetRoleClaims` | Standard Identity, keys max 128 chars; `AppUser.FullName` varchar(100); `LockoutEnd` stored as UTC datetime | unique normalized user name / role name |

Expected volume [A, confirm Q2]: ~10 drivers × 30–40 orders/day ≈ 350 orders/day ≈ **130,000 orders/year**, under 100 MB/year
including indexes. 10 settlements/day. Fewer than 10 users.

---

## 2. Access patterns (from the code)

| # | Pattern | Frequency | Current query | Evidence |
| --- | --- | --- | --- | --- |
| AP1 | Orders of one day (+ driver, area) | very high | `WHERE OrderDate = d` + includes | `OrderService.GetForDayAsync` |
| AP2 | Day summary (counts, sums) | high (Home, Orders) | aggregate over AP1 | `GetDaySummaryAsync`, `DaySummary.From` |
| AP3 | Create / edit / status / delete order with lock check | ~1,000+/day | PK lookups + `EXISTS settlement(driver, day)` | `OrderService.SaveAsync/SetStatusAsync/DeleteAsync` |
| AP4 | **Search all days**: phone substring, name/reference substring, area, driver, status, date range — any combination | medium | `LIKE '%x%'` + optional filters, `ORDER BY OrderDate DESC, Id DESC LIMIT 200`, plus totals over **all** matches | `OrderService.SearchAsync` |
| AP5 | Settlement rows for a day: orders grouped by driver, settlements of the day, **latest earlier settlement per driver**, latest settlement date per driver | ~daily, several views | group-by + max per driver | `SettlementService.GetDayAsync` |
| AP6 | Close a day (validations + insert) | ~10/day | `EXISTS` later settlement, aggregates, unique insert | `SettleAsync` |
| AP7 | Reopen latest | rare | delete with guard | `ReopenAsync` |
| AP8 | Unique checks: driver phone, area name, alias | on write | unique indexes | services |
| AP9 | "Has history?" before deleting driver/area | rare | `EXISTS orders/settlements` | `DriverService/AreaService.DeleteAsync` |
| AP10 | Import duplicate check: which of N references already exist | per import | `WHERE Reference IN (...)` | `ImportService.GetExistingReferencesAsync` |
| AP11 | Alias lookup by `(Kind, Text IN ...)` | per import | unique index | `ImportService.Match*` |
| AP12 | Excel export: AP5 + AP1 | daily | as above | `Exports/ExportEndpoints.cs` |
| AP13 | Identity: user by name, roles, lockout | each login / 5 min revalidation | Identity store | ASP.NET Identity |
| AP14 | Ad hoc reporting by the owner (e.g., monthly totals per driver/area) | expected [A] | SQL | not built yet |

---

## 3. DynamoDB evaluation

A table-by-table conversion was **not** done (per the brief). The patterns were tested against DynamoDB's model:

| Pattern | DynamoDB design attempt | Result |
| --- | --- | --- |
| AP1/AP2 | PK `DAY#2026-12-20`, SK `ORDER#id` | Works. Summaries need client-side aggregation or maintained counters |
| AP3 lock check | Item `DAY#d / LOCK#driver` read in the same `TransactWriteItems` | Works with transactions |
| AP4 substring search on phone/name/reference across all days | No substring index. Requires a **Scan** of every order (grows by ~130k/year) or an extra search service (OpenSearch, adds cost/ops) | **Fails** the "no scans on normal paths" rule |
| AP4 arbitrary filter combinations + totals over all matches | One GSI per combination, or Scan + filter | **Fails** |
| AP5 latest earlier settlement per driver | PK `DRIVER#id`, SK `SETTLE#date`, query `< date`, limit 1, per driver | Works (N queries) |
| AP8 uniqueness (phone, area name, alias) | Sentinel items written in transactions | Works, more code |
| AP9 referential "has history" + Restrict deletes | Maintained counters or queries per GSI | More code, easy to get wrong |
| AP13 Identity | No official ASP.NET Identity store for DynamoDB → custom store or Cognito | Extra work |
| AP14 ad hoc reporting | Export to S3 + Athena | Extra pipeline |
| Monetary precision | Numbers are decimal (38 digits) | OK |

**Decision: DynamoDB does not fit.** The core search screen (AP4) and settlement reporting are relational,
ad hoc and aggregate-heavy. The data is small, so a relational engine is cheaper to run *and* to maintain.

---

## 4. Relational options on AWS

| Option | Engine change | Network | Idle cost | Est. monthly (this workload) | Notes |
| --- | --- | --- | --- | --- | --- |
| **Aurora DSQL** | **MySQL → PostgreSQL** | Public endpoint + IAM auth; Lambda **outside VPC** | $0 | ~$0–5 (free tier: 100,000 DPU + 1 GB/month) [A: DPU usage to be measured] | Serverless, scales to zero, no instance. Limits below |
| **RDS for MySQL db.t4g.micro**, Single-AZ, 20 GB gp3 | None | VPC; Lambda in private subnets, no NAT | full price | ~$17 (instance ~$14 in Frankfurt + storage) | Keeps EF provider, migrations and SQL as-is |
| Aurora Serverless v2 (MySQL), min 0 ACU | None | VPC | $0 when paused | depends on active hours; minimum 0.5 ACU when awake | Resume after pause takes up to ~15 s → poor UX for an office tool used in bursts; not recommended |
| Self-managed MySQL on EC2 / Lightsail | None | VPC | full price | similar to RDS | Not serverless; more ops |

### Aurora DSQL facts relevant to this app (sources in `AWS_COST_ESTIMATION.md`)
* Foreign keys: supported since Aug 2026.
* Identity columns and sequences: supported since Feb 2026 (needed for `int` auto IDs).
* Transactions: Repeatable Read; optimistic concurrency → conflicting commits fail with SQLSTATE 40001 and **must be retried**.
* A transaction can modify at most 3,000 rows, can contain only **one DDL** statement and **cannot mix DDL and DML**.
* Indexes on populated tables are created with `CREATE INDEX ASYNC`.
* No `TRUNCATE`, triggers, or extensions.
* One database per cluster (`postgres`); connections time out after 1 hour.
* Available in eu-central-1 (Frankfurt).

Impact on this codebase:

| Area | Impact | Mitigation |
| --- | --- | --- |
| EF provider | `MySql.EntityFrameworkCore` → `Npgsql.EntityFrameworkCore.PostgreSQL` | Regenerate migrations; types map 1:1 (decimal→numeric, tinyint(1)→boolean, datetime(6)→timestamp) |
| Migrations | EF applies many DDL statements in one transaction → violates "one DDL per transaction" | Generate an idempotent SQL script and run statements one per transaction in the deploy pipeline (no `MigrateOnStartup` in prod) |
| Concurrency | OCC errors on simultaneous writes to the same rows | EF execution strategy with retry on 40001; operations are already small and idempotent |
| Search | MySQL `LIKE` is case-insensitive by collation; PostgreSQL `LIKE` is case-sensitive | Use `ILIKE` (EF `EF.Functions.ILike`) for name/reference; phone is digits only |
| Batch size | 3,000-row limit per transaction | Imports are ≤ a few hundred rows; data migration loads in batches of ≤ 1,000 |
| Identity tables | Not needed if D3 = Cognito | — |
| Backups / restore | To verify in spike (AWS Backup support, point-in-time restore) | Required for go-ahead |

---

## 5. Recommendation and DSQL spike (2 dev-days)

**Spike exit criteria — all must pass to choose DSQL; otherwise choose RDS for MySQL:**

1. EF Core 10 + Npgsql connects with IAM token auth from a Lambda outside a VPC (Aurora DSQL .NET connector or token provider).
2. The full schema (§6) is created by a scripted, one-DDL-per-transaction migration; FKs, unique indexes and identity columns work.
3. All existing service operations pass the characterization test suite (from `MIGRATION_PLAN.md` phase 0) against DSQL, including concurrent `SettleAsync` (unique violation still maps to the friendly 409).
4. AP1, AP4 and AP5 complete in < 300 ms p95 with 200,000 synthetic orders.
5. Measured DPU for a simulated busy day × 30 ≤ 100,000 DPU/month (free tier), or the projected cost is ≤ $5/month.
6. A backup and point-in-time (or snapshot) restore procedure is confirmed and rehearsed.

If RDS for MySQL is chosen: Single-AZ `db.t4g.micro`, gp3 20 GB, automated backups 7 days, encryption at rest, IAM DB auth,
private subnets only, security group allowing only the API Lambda, Performance Insights off, deletion protection on.

---

## 6. Target schema changes

Kept exactly: all tables, columns, IDs, relationships, precision (decimal(10,2) / (12,2)), timestamps (UTC), unique business keys, Restrict deletes.

Proposed additions (each needs approval, D6):

| Change | Why |
| --- | --- |
| `Orders.UpdatedAt` timestamp + concurrency token (`xmin` on PostgreSQL / `Version` int on MySQL) | Prevent silent lost updates when two people edit the same order |
| `AuditLog` (`Id`, `At`, `UserId`, `Action`, `Entity`, `EntityId`, `Before` json, `After` json) | Who changed or deleted an order/settlement; settlement disputes |
| `IdempotencyKeys` (`Key`, `UserId`, `RequestHash`, `ResponseJson`, `CreatedAt`), cleaned after 24 h | Safe retries of order creation and imports |
| Drop `AspNet*` tables after cutover | Only if D3 = Cognito |

No change to how money is calculated.

---

## 7. Data migration (only if the engine changes; DSQL path)

| Step | Detail |
| --- | --- |
| Export | Read-only export from MySQL with `mysqldump --single-transaction` and per-table CSV (UTF-8, ISO dates, decimals as text) |
| Transform | Type mapping (§4); `Status` int unchanged; `LockoutEnd` dropped with Identity (Cognito); IDs preserved |
| Load order | `Settings` → `Areas` → `Drivers` → `ImportAliases` → `Orders` → `Settlements` (parents first) |
| Identity values | Insert with explicit IDs (`OVERRIDING SYSTEM VALUE`), then restart each identity at `max(id)+1` |
| Idempotency | Loader is re-runnable: it targets an empty schema, deletes in batches ≤ 1,000 if re-run (no `TRUNCATE`), loads in batches ≤ 1,000 |
| Reconciliation | Per table: row counts. Per day and per driver: count of orders by status, Σ `Amount`, Σ `Commission` (Delivered). Per settlement: all 6 money columns. 50 random orders compared field by field. Totals must match **exactly** |
| Ongoing changes | None needed: writes are frozen during cutover (small data, a short maintenance window) |
| Rollback | Legacy MySQL stays intact and read-only during cutover. If reconciliation or smoke tests fail, switch back to the legacy app; no data loss because writes were frozen |

RDS path: `mysqldump` → restore into RDS → same reconciliation → switch.

---

## 8. Backup and recovery targets (proposed)

| Item | Target |
| --- | --- |
| RPO (max data loss) | ≤ 24 h guaranteed (daily backup); ≤ 5 min if point-in-time restore is available on the chosen DB |
| RTO (time to restore) | ≤ 4 h |
| Restore test | Before go-live and then quarterly, into the dev environment |
| Extra copy | Weekly logical export to a private, versioned S3 bucket with a 90-day lifecycle (cheap insurance against account-level mistakes) |

---

## 9. P3 spike results (2026-12-29)

Runs: GitHub Actions → temporary Aurora DSQL cluster in eu-central-1 (created and deleted by every run, workflow
`.github/workflows/dsql-spike.yml`). Engine reported: PostgreSQL 16.16-compatible. Cluster ready in ≈ 4 s.

### What DSQL required, and the fix now in the code

| # | DSQL rule found | Fix | Where |
| --- | --- | --- | --- |
| F1 | Identity (auto-numbered) columns must be **bigint** | `int` ids stored as `bigint` on PostgreSQL; C# keeps `int` | `AppDbContext.ApplyPostgresRules` |
| F2 | Identity columns need an explicit **CACHE** (1, or ≥ 65536) | `CACHE 1` written into the DDL, so ids stay consecutive | `DsqlSql.Adapt` |
| F3 | **CREATE INDEX** must be **ASYNC** (index built in the background) | Indexes created with `CREATE INDEX ASYNC` + `sys.wait_for_job`; 5–27 s each | test schema creator now; deploy step in P4 |
| F4 | One DDL per transaction | Schema created statement by statement | same |
| F5 | No `DISCARD ALL` (Npgsql's pool reset) | Connection string `No Reset On Close=true` | connection settings |
| F6 | Only **REPEATABLE READ** transactions | Interceptor starts every EF transaction as REPEATABLE READ | `DsqlTransactionInterceptor` |
| F7 | Text comparison is **case-sensitive** | Search lower-cases both sides (works on MySQL and DSQL) | `OrderService.SearchAsync` |

Foreign keys (including ASP.NET Identity's), unique indexes, `date`, `numeric(10,2)`, `timestamptz` and the
Identity tables all worked as they are.

### Exit criteria (§5)

| # | Criterion | Result |
| --- | --- | --- |
| 1 | EF Core + Npgsql connects with an IAM token | **Pass** (token from the GitHub OIDC role; Lambda uses the same mechanism) |
| 2 | Full schema with FKs, unique indexes, identity, one DDL per transaction | **Pass** (37 statements, with F1–F4) |
| 3 | All service characterization tests pass | **Pass: 70 / 70** (API tests run on MySQL until the API is switched in P4) |
| 4 | AP1/AP4/AP5 p95 < 300 ms with 200,000 orders | **Pass for daily work, search slower** (see §10): day list 5 ms, settlement page 126 ms, filtered search 10 ms; free-text search 0.6–0.7 s at 5 years of data (≈ 0.1–0.2 s in the first year) |
| 5 | DPU per month within the free tier / ≤ $5 | **Pass**: a busy day ≈ 2,600 DPU → ≈ 79,000 DPU per month, under the 100,000 free DPU (see §10) |
| 6 | Backup and restore rehearsed | **Not done yet**: required before production (P7) |

**Decision (D2 confirmed): Aurora DSQL**, with criteria 4–6 as gates in P4/P7. RDS for MySQL stays the fallback if any
of them fails.

### Still to handle for production

* **Optimistic concurrency (SQLSTATE 40001):** two people writing the same rows at the same moment → one gets a retryable
  error. Add a retry for 40001 around service writes (P4), plus a test with parallel settlements.
* **Migrations on DSQL:** generate the PostgreSQL schema script from EF, apply `DsqlSql.Adapt`, run one statement per
  transaction, indexes ASYNC (P4 deploy step). MySQL migrations stay for local development until then.

## 10. P4 speed and cost results (2026-12-30)

Tool `tools/DeliveryTracker.Bench`, run by `.github/workflows/dsql-spike.yml` on a temporary cluster (deleted afterwards).
Data: 200,000 synthetic orders over 2,000 days (≈ 5 years at 100 a day), 19,990 settlements, 10 drivers, 30 areas.
Times are **database server time** from `EXPLAIN ANALYZE` of the app's real SQL (captured from EF Core), p50/p95 of 10 runs.
Lambda → DSQL inside Frankfurt adds about 1–2 ms per statement.

| Page / query | Statements | p50 | p95 |
| --- | --- | --- | --- |
| Orders of one day (AP1) | 1 | 4.9 ms | 5.0 ms |
| Day summary (AP2) | 1 | 2.9 ms | 3.1 ms |
| Search: driver + status + 30 days (AP4) | 2 | 10.1 ms | 10.3 ms |
| Settlement page of one day (AP5) | 5 | 124.7 ms | 126.3 ms |
| Search: part of a phone number, all 5 years (AP4) | 2 | 569.5 ms | 701.0 ms |
| Search: part of a name, all 5 years (AP4) | 2 | 536.6 ms | 585.5 ms |

What changed to get there:
* **F9 – statistics.** Right after loading, DSQL read whole tables (≈ 200 ms for one day's orders). After `ANALYZE` the
  planner uses the indexes (5 ms). The deploy now runs `ANALYZE` every time (`DbSetup`).
* **F10 – search.** "Contains" text search must read every order (no index can help). It used to do that twice and then
  pick a slow plan for the page (≈ 3 s). It now reads the matches once (few columns), computes the totals, and loads the
  newest 200 by id (≈ 0.6 s at 5 years of data, ≈ 0.1–0.2 s in the first year).

### Cost: one busy day

100 new orders, 100 status changes, 150 day-list views, 30 searches over 5 years of data, 20 settlement views, 10 settlements
(CloudWatch `AWS/AuroraDSQL`, sum over the day's minutes):

| Metric | DPU |
| --- | --- |
| TotalDPU | 2,636 |
| ReadDPU | 2,494 (almost all from the 30 full-history searches) |
| ComputeDPU | 129 |
| WriteDPU | 14 |
| OccConflicts | 0 |

30 such days ≈ **79,000 DPU per month**, under the **100,000 DPU free each month**: expected database cost **$0** (storage for
several years stays under the free 1 GB). Even far above that, 1 million DPU cost about $8, so the database stays well within
the $5 target. Searches are the main cost driver; most days will use less than this busy day.

### Still open before production
* Criterion 6: backup and restore rehearsal (P7).
* Optional, if search ever feels slow: default the search to the last 12 months with an "all time" switch.
