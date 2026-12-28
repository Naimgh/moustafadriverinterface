# Target Architecture — Delivery Tracker on AWS Serverless

Status: proposal for approval. Date: 2026-12-26. Nothing here is implemented yet.
Prerequisite reading: `AS_IS_ARCHITECTURE.md`.

---

## 1. Decisions that need your approval

| # | Decision | Recommendation | Alternatives | Section |
| --- | --- | --- | --- | --- |
| D1 | New UI technology | **Blazor WebAssembly + MudBlazor** if you have no specific reason for React; otherwise React + TypeScript + Vite + MUI as in the brief | see §3 | §3 |
| D2 | Database | **Aurora DSQL (PostgreSQL-compatible, serverless)** if a 2-day spike passes; fallback **RDS for MySQL db.t4g.micro** | DynamoDB (rejected), Aurora Serverless v2 | `DATABASE_DESIGN.md` |
| D3 | Authentication | **Amazon Cognito user pool (Essentials tier), groups Admin/Staff** | Keep ASP.NET Identity, issue own JWTs | §6 |
| D4 | Region | **eu-central-1 (Frankfurt)** | eu-west-1 (Ireland, slightly cheaper RDS), me-central-1 (UAE) | `AWS_COST_ESTIMATION.md` |
| D5 | Order status rules | **Keep current behaviour** (any status ↔ any status) for parity; optionally restrict later | Enforce Assigned → Delivered/Returned, undo → Assigned only | §7.4 |
| D6 | Additions not in the current app | Propose, each separately: audit log, optimistic concurrency on orders, idempotency keys | Skip | §7 |
| D7 | Interim production | Go live now on the prepared Hetzner VPS (Blazor Server) as the parity baseline; move to AWS at cutover | Wait for AWS | `MIGRATION_PLAN.md` |

---

## 2. Architecture options

| Option | What it is | Monthly cost (est.) | Effort | Risk | Verdict |
| --- | --- | --- | --- | --- | --- |
| A. Lift and shift | Current Blazor Server app on one small always-on host (VPS / EC2) | ~€6–8 (Hetzner) | ~0 (already prepared) | Low | Not serverless; fine as interim |
| **B. Serverless modular monolith** | Static SPA on S3 + CloudFront; **one** ASP.NET Core API Lambda behind API Gateway HTTP API; relational DB; Cognito | ~$1–6 (DSQL) or ~$17–20 (RDS) | 55–80 dev-days | Medium | **Recommended target** |
| C. Microservices | Function per feature, queues, many stacks | higher | much higher | High | Rejected: no requirement justifies it |

Why one Lambda ("Lambdalith"): the whole API is ~30 endpoints over one database and one set of rules.
One function means one deployment, one cold-start profile, shared DI and EF model, and the same code runs
locally under Kestrel. It can be split later if a hot path ever needs it.

---

## 3. Frontend options (D1)

The current UI is Blazor Server (`AS_IS_ARCHITECTURE.md` §1). It must become a static client because Lambda
cannot hold WebSocket circuits.

| Criterion | Blazor WebAssembly + MudBlazor | React + TypeScript + Vite + MUI (brief) |
| --- | --- | --- |
| Code reuse | High: MudBlazor markup, dialogs, validation and DTOs reused; pages need refactoring to call the API instead of services | Low: all 9 pages and 7 dialogs rewritten |
| Languages to maintain | 1 (C#) | 2 (C#, TypeScript) |
| Estimated UI effort | ~12–16 dev-days | ~22–28 dev-days |
| First-load size | Larger (.NET runtime, ~2–4 MB compressed) [A] | Smaller (~300–600 KB) [A] |
| Ecosystem / hiring | Smaller | Larger |
| RTL / Arabic | Already working | MUI RTL setup required (`stylis-plugin-rtl`) |
| Hosting | Static files on S3 + CloudFront (same) | Same |

**Recommendation:** Blazor WebAssembly unless hiring, team skills or a mobile roadmap favour React. Both fit
the rest of this design unchanged. Effort numbers in `MIGRATION_PLAN.md` are given for both.

---

## 4. Target diagram

```
                 ┌──────────────────────── AWS account, eu-central-1 ───────────────────────────┐
 Staff browser ──┼─> CloudFront (HTTPS, OAC) ──> S3 private bucket: SPA static files          │
 (phone/desktop) │        │                                                                    │
                 │        └─ /api/* ──> API Gateway HTTP API ── JWT authorizer (Cognito) ──┐   │
                 │                                                                         ▼   │
                 │                         Lambda "api" (.NET 10, arm64, ASP.NET Core minimal API)
                 │                           ├─ Application services (reused C# rules)        │
                 │                           ├─ EF Core ──> Aurora DSQL  (D2)  | RDS MySQL     │
                 │                           ├─ S3 private bucket: PDF uploads (presigned PUT) │
                 │                           └─ Cognito admin API (user management)            │
                 │   Cognito user pool (Admin/Staff groups, managed login)                      │
                 │   CloudWatch Logs + metrics + alarms; AWS Budgets                            │
                 └──────────────────────────────────────────────────────────────────────────────┘
 GitHub Actions ── OIDC role (no stored keys) ──> CDK deploy (dev, prod)
```

* **DSQL path:** Lambda runs **outside a VPC** and connects to DSQL with IAM tokens over TLS. No NAT, no VPC endpoints.
* **RDS path:** Lambda runs in private subnets. No NAT gateway: S3 is reached through a free gateway endpoint, tokens are
  validated by API Gateway (outside the VPC), and the DB uses IAM auth or an encrypted environment secret. The
  user-management endpoints call the Cognito API, which needs internet access, so they run in a **second small Lambda outside the VPC**
  (it never touches the DB).

---

## 5. Repository structure (proposed)

```
DeliveryTracker.slnx
src/
  DeliveryTracker.Domain/          entities, OrderStatus, DaySummary, settlement maths (pure C#, no EF/UI)
  DeliveryTracker.Application/     services (from Services/*), DTOs, validators, interfaces (IClock, ICurrentUser, IFileStore)
  DeliveryTracker.Infrastructure/  AppDbContext, migrations, PdfPig parser, ClosedXML exporter, S3 store, Cognito user admin
  DeliveryTracker.Api/             minimal API endpoints, auth policies, OpenAPI, ProblemDetails, Lambda hosting
  DeliveryTracker.Web/             CURRENT Blazor Server app — kept running until cutover, switched to reference Application
  DeliveryTracker.Client/          new UI (Blazor WASM)   — or —   web/ (React + Vite) if D1 = React
infra/                             AWS CDK app (C#), stacks: Network?, Data, Api, Frontend, Auth, Observability; envs dev/prod
tests/
  DeliveryTracker.Domain.Tests/        unit
  DeliveryTracker.Application.Tests/   integration against a real DB in Docker (Testcontainers)
  DeliveryTracker.Api.Tests/           HTTP tests (WebApplicationFactory), authorization matrix
  e2e/                                 Playwright end-to-end (Arabic RTL, mobile viewport)
.github/workflows/                 ci.yml (build+test), deploy-dev.yml, deploy-prod.yml (manual approval)
docs/modernization/                these documents
```

Reuse of existing C#:

| Existing | Target | Change needed |
| --- | --- | --- |
| `Services/OrderService.cs` | Application | Remove MudBlazor `ColorOf` (move to UI); return DTOs; add role checks via `ICurrentUser` |
| `Services/SettlementService.cs` | Application | Add Admin check in `SettleAsync`/`ReopenAsync` (today UI-only) |
| `Services/DriverService.cs`, `AreaService.cs`, `SettingsService.cs` | Application | Minimal |
| `Services/UserService.cs` | Infrastructure (Cognito) or unchanged (if D3 = Identity) | Re-implement on Cognito admin APIs |
| `Services/Import/*` | Application + Infrastructure | Read PDF from S3 instead of browser stream |
| `Exports/ExportEndpoints.cs` | Api + Infrastructure | Unchanged logic |
| `Services/AppClock.cs` | Domain `IClock` | Replace static state with an injected clock read from settings |
| `Data/*`, `Migrations/*` | Infrastructure | Unchanged (RDS) or regenerated for PostgreSQL (DSQL) |

---

## 6. Authentication and authorization (D3)

| Criterion | **Cognito (recommended)** | Keep ASP.NET Identity |
| --- | --- | --- |
| Password storage | AWS-managed | Our DB |
| Cost at < 10,000 users | Free (Essentials tier) | Free |
| Token validation | API Gateway JWT authorizer, before Lambda runs | In Lambda |
| User migration | Re-create ~5 users; they set new passwords | None |
| Lockout / brute force | Cognito built-in protections | Existing lockout (`Program.cs:54`) |
| Arabic login screens | Managed login localisation to verify [?]; else custom login page in the SPA | Existing pages |
| Disable user / force sign-out | `AdminDisableUser` + `AdminUserGlobalSignOut` | Security stamp |

Authorization policies (enforced in the API, not just hidden in the UI):

| Policy | Who | Endpoints |
| --- | --- | --- |
| `Authenticated` | Admin, Staff | orders, search, import, settlements (read/export), dashboard, me |
| `Admin` | Admin | drivers write, areas write, settings write, users, settlements close/reopen, create areas from import |

---

## 7. API design

Base path `/api/v1`. JSON. Errors as RFC 9457 Problem Details. Dates `yyyy-MM-dd` (business day in the configured time zone);
timestamps UTC ISO-8601. Money as decimal strings with 2 places (never floats in JSON).

### 7.1 Routes

| Method | Route | Policy | Maps to |
| --- | --- | --- | --- |
| GET | `/me` | Authenticated | user name, role, settings needed by UI |
| GET | `/dashboard/today` | Authenticated | `OrderService.GetDaySummaryAsync` |
| GET | `/orders?date=&driverId=&status=` | Authenticated | `GetForDayAsync` (+ filters server-side) |
| POST | `/orders` (header `Idempotency-Key`) | Authenticated | `SaveAsync` (new) |
| PUT | `/orders/{id}` | Authenticated | `SaveAsync` (edit) |
| PATCH | `/orders/{id}/status` | Authenticated | `SetStatusAsync` |
| DELETE | `/orders/{id}` | Authenticated | `DeleteAsync` |
| GET | `/orders/search?text=&areaId=&driverId=&status=&from=&to=&page=&pageSize=` | Authenticated | `SearchAsync` (paged; summary over all matches) |
| GET/POST/PUT | `/drivers`, `/drivers/{id}` | read: Authenticated, write: Admin | `DriverService` |
| PATCH/DELETE | `/drivers/{id}/active`, `/drivers/{id}` | Admin | `DriverService` |
| GET/POST/PUT/PATCH/DELETE | `/areas…` | read: Authenticated, write: Admin | `AreaService` |
| GET/PUT | `/settings` | read: Authenticated, write: Admin | `SettingsService` |
| GET | `/settlements?date=` | Authenticated | `SettlementService.GetDayAsync` |
| POST | `/settlements` `{driverId, day, amountReceived, notes}` | **Admin** | `SettleAsync` |
| DELETE | `/settlements/{driverId}/{day}` | **Admin** | `ReopenAsync` |
| GET | `/settlements/export?date=` | Authenticated | ClosedXML `.xlsx` |
| POST | `/imports/uploads` → presigned S3 PUT URL | Authenticated | new |
| POST | `/imports/parse` `{uploadKeys[]}` → rows, matches, duplicates, warnings | Authenticated | `TaskListPdfParser`, `ImportService` match/duplicate |
| POST | `/imports/commit` (header `Idempotency-Key`) | Authenticated (new areas: Admin) | `ImportService.ImportAsync` + `RememberAsync` |
| GET/POST/PUT/DELETE | `/users…`, `POST /users/{id}/reset-password`, `PATCH /users/{id}/disabled` | Admin | `UserService` (Cognito) |

### 7.2 Cross-cutting

* **Validation:** request DTO validation at the edge, plus the existing service rules (which already return user-facing Arabic messages → mapped to 400 Problem Details).
* **Errors:** central exception handler; 400 validation, 401/403 auth, 404, 409 conflict (locked day, duplicate phone, concurrent settlement), 500 with a correlation ID and no internals.
* **Logging:** structured JSON; correlation ID = API Gateway request ID propagated as `traceId`. **Never log** phone numbers, names, addresses, amounts per customer, tokens or PDFs.
* **OpenAPI:** generated from the API project; typed client generated for the SPA.
* **Pagination:** search paged (default 50, max 200, keeps today's "newest 200" behaviour). Day lists are bounded (≈350–500/day) and returned whole, with a hard cap.
* **Time:** injected `IClock` using the settings time zone; no static state.

### 7.3 Idempotency

* `POST /orders` and `POST /imports/commit` accept an `Idempotency-Key`; the first response is stored for 24 h and replayed on retry (new table, D6).
* Import is already duplicate-safe by `Reference` (Issue Num) (`ImportService.GetExistingReferencesAsync`).
* Settlement creation is idempotent by its unique `(DriverId, Day)` constraint; a retry returns 409 with the existing settlement.
* There are **no payment callbacks** in this system (verified), so payment idempotency is not applicable today.

### 7.4 Order state transitions (D5)

Current behaviour (kept for parity): status may be set to any value; the only guard is the settlement lock.
Optional stricter rule (needs approval): `Assigned→Delivered`, `Assigned→Returned`, `Delivered→Assigned`, `Returned→Assigned` (undo); `Delivered↔Returned` only through `Assigned`.

---

## 8. Running locally and on Lambda

* One `Program.cs` for the API. `builder.Services.AddAWSLambdaHosting(LambdaEventSource.HttpApi)` turns it into a Lambda handler when deployed and is inactive under `dotnet run` (package `Amazon.Lambda.AspNetCoreServer.Hosting`) [A: confirm package version for .NET 10 during the spike].
* Local: API on Kestrel + local DB (MySQL in Docker, or PostgreSQL for the DSQL path); SPA dev server proxies `/api` to it; auth via a dev Cognito pool or a local test JWT issuer.
* Lambda settings: .NET 10 managed runtime `dotnet10`, arm64, 1024 MB, timeout 29 s (HTTP API limit 30 s), ReadyToRun. No provisioned concurrency.
* Cold start for ASP.NET Core on Lambda is typically 1–3 s [A: measure]; acceptable for an office tool. Options if needed: smaller startup, SnapStart (verify .NET 10 support).
* Payload limits: Lambda synchronous responses are capped at 6 MB → Excel files are far below; PDFs go through S3 presigned uploads, not the API body.

---

## 9. Background jobs and integrations

| Today | Target |
| --- | --- |
| Nightly `mysqldump` cron on the VPS | Managed DB backups (RDS automated backups / AWS Backup for DSQL — verify DSQL backup options in the spike) |
| No in-app jobs | None needed. Upload cleanup via S3 lifecycle rule (delete after 30 days). Idempotency-key cleanup on write or via EventBridge Scheduler if required |
| No external integrations | None |

---

## 10. Coexistence during migration

The current Blazor Server app keeps working until the new UI reaches parity:

1. Extract Domain/Application/Infrastructure; the Blazor app references them (no behaviour change, proven by tests).
2. Add the API project against the **same** database; the new UI is built module by module against it.
3. Both UIs can run side by side in the dev environment and against a copy of production data.
4. Cutover moves data (if the engine changes) and switches DNS; the Blazor app stays deployable as rollback for a defined period.

Details, gates and rollback: `MIGRATION_PLAN.md`.
