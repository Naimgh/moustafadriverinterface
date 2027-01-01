# Approved Decisions — Delivery Tracker Modernization

Approved by the owner on 2026-12-28. These override the recommendations in the other documents where they differ.

| # | Decision | Approved choice | What it changes |
| --- | --- | --- | --- |
| D1 | New UI | **React + TypeScript + Vite + MUI (RTL)** | UI effort 22–28 dev-days (`MIGRATION_PLAN.md` P5) |
| D2 | Database | **Aurora DSQL** (first chose RDS MySQL; changed to DSQL on 2026-12-28 because the budget is about $5/month) | P3 spike still required; RDS MySQL stays the fallback if the spike fails |
| D3 | Login | **Keep ASP.NET Core Identity** (no Cognito) | See "Login on Lambda" below |
| D4 | Region | **eu-central-1 (Frankfurt)** | — |
| D5 | Order status rules | **Keep free switching between statuses** (parity), and record every change in the audit log | No new restriction; mistakes stay one click to fix |
| D6 | Additions | **Yes**: audit log, concurrency token on orders, idempotency keys | `DATABASE_DESIGN.md` §6 |
| D7 | Interim hosting | **No Hetzner**: go straight to AWS | `DEPLOY.md` stays in the repo but is not used |

## Facts from the owner that change the plan

| Fact | Effect |
| --- | --- |
| **No real data yet** | No data migration (P6 drops to schema creation + seed). Cutover is simply "go live". Rollback = redeploy previous version |
| About **100 orders/day** on average (not 350) | ~80,000 API requests/month. Lambda, API Gateway, CloudFront, S3 stay inside free allowances; DSQL expected $0–2/month |
| **No domain** | Use the default `https://xxxx.cloudfront.net` address. A domain can be added later (Route 53 or any registrar, ~$10–15/year) |
| **Budget about $5/month** | Fits the DSQL design (expected ≈ $0.50–3/month). Budgets alerts at $3, $5 and $10 |

## Login on Lambda with ASP.NET Identity (D3)

* The React app and the API are served from the **same CloudFront address** (`/` → S3, `/api/*` → API Gateway),
  so the Identity **cookie** works without cross-site problems. Cookie: `Secure`, `HttpOnly`, `SameSite=Strict`.
* Antiforgery: the API requires an `X-XSRF-TOKEN` header on every write, issued by `GET /api/v1/antiforgery`.
* Lambda instances are stateless, so the cookie-encryption keys (Data Protection) are stored **in the database**
  (`PersistKeysToDbContext`), not in `App_Data/keys`.
* Identity tables (`AspNet*`) move to DSQL with the other tables. Passwords are re-created at go-live (no real users yet).
* Lockout, security stamp and roles Admin/Staff keep working as today. Login gets rate limiting (API Gateway throttling + lockout).
* No VPC is needed at all: DSQL uses IAM tokens from the Lambda role, so there is no NAT or endpoint cost.

## Updated totals

| Item | Before | Now |
| --- | --- | --- |
| Effort | 59–78 dev-days (React) | **≈ 52–70 dev-days** (no data migration, no Cognito work) |
| Monthly AWS cost | $1–4 (DSQL) | **≈ $0.50–3** at 100 orders/day |

## Progress

| Phase | Status | Notes |
| --- | --- | --- |
| P0 Safety net | **Done 2026-12-29** | 56 characterization tests + CI on GitHub (MySQL container) |
| P1 Extract layers | **Done 2026-12-29** | See below. 61 tests green |
| P2 JSON API | **Done 2026-12-29** (part 1) | `DeliveryTracker.Api`, see `API.md`. 73 tests green |
| P2 part 2 | **Done 2026-12-29** | D6: audit log, order versions, idempotency keys. 84 tests green |
| P3 DSQL spike | **Done 2026-12-29** | 70/70 Core tests on Aurora DSQL; 7 DSQL rules found and handled; perf, DPU and backup measured in P4/P7. See DATABASE_DESIGN.md §9 |
| P4 AWS infrastructure (dev) | **Done 2026-12-30** | `DeliveryTracker-dev` in eu-central-1 (AWS_SETUP.md); first-admin setup key (SSM); retry on DSQL write conflicts; speed and cost measured: daily pages 3–125 ms, full-history search ≈ 0.6 s, ≈ 79k DPU/month (free tier) — DATABASE_DESIGN.md §10 |
| P5 React app | **In progress** | Step 1 deployed 2026-12-31: login, first-admin setup (one-time key), layout, Arabic RTL, phone bottom bar (`web/app`). Step 2 deployed: settings, areas, drivers. Step 3 deployed: orders. Step 4 deployed: search. Step 5 deployed: PDF import. Steps 6–8 deployed 2026-12-31: settlement (close/reopen, print, Excel; Lambda sends .xlsx as base64), users (admin), home dashboard. All screens of the old app now exist in React; next is the user's full test, then P6 |
| P6 Data migration | **Postponed (2027-01-01, your decision: no real data yet)** | Tool ready: `tools/DeliveryTracker.DataMove` (copy MySQL ⇄ DSQL, full row check, made-up rehearsal data), 3 tests pass in CI. Rehearsal workflow `migration-rehearsal.yml` (branch `spike/rehearsal-*`) not yet run to the end. Run both rehearsals before moving real data. |

### P1 as built

* One library, `DeliveryTracker.Core` (entities, `AppDbContext`, migrations, services, PDF parser, Excel workbook),
  instead of three (Domain / Application / Infrastructure). At this size a further split adds projects but no safety;
  the Lambda API will reference Core exactly as the Blazor app does.
* `IClock` / `ZonedClock` (singleton) replaces the static `AppClock`.
* `ICurrentUser` + server-side admin checks: settle, reopen, driver/area writes (includes new areas from the import),
  settings, user management. First admin creation is still allowed when there are no users.
* `Settlement.SettledBy` is taken from the signed-in user instead of a value passed by the page.
* MudBlazor removed from the business code (`OrderStatusColors` lives in the UI).
* Migrations now live in Core: `dotnet ef migrations add <Name> --project ../DeliveryTracker.Core` from `src/DeliveryTracker.Web`.

### P2 as built

* New project `src/DeliveryTracker.Api` (minimal APIs) referencing Core only. Lambda hosting is wired and inactive locally.
* Auth: Identity cookie (`Secure`, `HttpOnly`, `SameSite=Strict`), 401/403 instead of redirects, `X-XSRF-TOKEN` on all changes,
  login rate limit. Admin policy on endpoints, plus the Core checks from P1.
* Money is sent as a JSON number (2 decimals), not as a string: amounts are small, and numbers keep the React code simple.
* The PDF import accepts a multipart upload for now; P4 moves the upload to S3 with the same response.
* The Blazor app is unchanged and keeps working on the same database.

### P2 part 2 as built (D6)

* Migration `AddAuditVersionsIdempotency` (additive only): `Orders.Version` (existing orders = 1), tables `AuditLog`, `IdempotencyRecords`.
* Order versions are checked in the Core services, so the Blazor app gets the same protection (its edit dialog and status buttons send the version).
* Audit lines are written in the same database save as the change (a transaction for new orders, which need their id first).
* Migrations are generated on GitHub: push a branch `gen/<MigrationName>`; the "Generate EF migration" workflow commits the
  migration back to that branch; review it and bring the files into `modernization`. Delete the `gen/` branch afterwards.

### P4 as built

* `infra/cdk` (C#): Aurora DSQL cluster, Lambda (.NET 10, arm64, 1 GB, 29 s), HTTP API (20 req/s, burst 50), private S3 bucket,
  CloudFront (one HTTPS address: `/*` web files, `/api/*` the API, security headers). No VPC, no NAT, nothing always-on.
* The Lambda signs in to DSQL as the database role `app` (rows only, no schema changes) with its own IAM role (`dsql:DbConnect`).
  The deploy signs in as `admin` only to create the schema and the role (`tools/DeliveryTracker.DbSetup`).
* Login cookie keys are stored in the database (`DataProtectionKeys`), so every Lambda instance accepts the same cookie.
* Deploy: push `deploy/dev` → GitHub Actions (OIDC, no keys) → CDK through the bootstrap roles → database setup → smoke test.
* DSQL finding F8: `public` is a system schema; `GRANT USAGE ON SCHEMA public` is refused (and not needed).
