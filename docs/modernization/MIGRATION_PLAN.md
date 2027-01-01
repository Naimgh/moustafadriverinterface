# Migration Plan — Delivery Tracker → AWS Serverless

Status: proposal for approval. Date: 2026-12-26.
Rule for every phase: small, testable steps; build and run all tests after each step; nothing reaches production,
DNS or any database with real data without your explicit approval. Work happens on a branch `modernization`
(created only after you approve this plan).

---

## 1. Phase overview

| Phase | Goal | Effort (dev-days) | Depends on | Gate |
| --- | --- | --- | --- | --- |
| P0 | Safety net: characterization tests + CI on the **current** code | 5–6 | approval | G0 |
| P1 | Extract Domain / Application / Infrastructure; legacy app uses them, no behaviour change | 4–5 | G0 | G1 |
| P2 | JSON API (OpenAPI, DTOs, validation, Problem Details, auth policies, logging) | 7–9 | G1 | G2 |
| P3 | Database spike (Aurora DSQL) and decision D2 | 2 (0 if you choose RDS MySQL now) | G1, parallel with P2 | G3 |
| P4 | Infrastructure as code (CDK) + CI/CD to a **dev** environment | 6–9 | G2, G3, AWS access model (§5) | G4 |
| P5 | New UI, one module at a time, side by side with the legacy UI | 12–16 (Blazor WASM) · 22–28 (React) | G4 | G5.1…G5.8 |
| P6 | Data migration tooling + two rehearsals | 2 (RDS) · 4–5 (DSQL) | G3, G4 | G6 |
| P7 | Production environment, restore test, UAT, cutover | 3–4 | G5.*, G6 | **G7 (your go/no-go)** |
| P8 | Hypercare 2 weeks; decommission legacy after 30 days | — | G7 | your approval |
| | **Total incl. ~15% contingency** | **≈ 47–64 (Blazor WASM) · ≈ 59–78 (React)** | | |

At one developer full time that is roughly **2.5–4 months**. These are planning estimates (±30%), not quotes.

---

## 2. Phase details

### P0 — Safety net (before touching anything)
* Test projects: `Domain.Tests` (pure maths: `DaySummary`, due/balance), `Application.Tests` (services against real MySQL in Docker via Testcontainers), PDF parser golden tests.
* One test per rule in `AS_IS_ARCHITECTURE.md` §4 and per row in `FEATURE_PARITY_CHECKLIST.md` marked *auto*.
* **Test data must be synthetic.** The sample Bolt Drop PDF contains real customer names and phone numbers. We generate a look-alike PDF with fake data for the repository.
* GitHub Actions `ci.yml`: build + test on every push and PR.
* **G0:** all characterization tests pass on the unchanged code; CI green.

### P1 — Extract layers
* Move entities/rules to `Domain`, services to `Application`, EF/PdfPig/ClosedXML to `Infrastructure`.
* Remove the MudBlazor dependency from `OrderService` (`OrderStatusInfo.ColorOf` → UI).
* Replace static `AppClock` with an injected `IClock`.
* Add `ICurrentUser` and enforce Admin checks **inside** `SettleAsync`, `ReopenAsync` and import area creation (today UI-only).
* The Blazor app references the new projects.
* **G1:** P0 suite unchanged and green; manual smoke of all 9 pages; no schema change.

### P2 — API
* Endpoints in `TARGET_ARCHITECTURE.md` §7.1, Problem Details, request validation, OpenAPI document, correlation IDs, structured logs without PII.
* Authorization matrix tests: every endpoint × {anonymous, Staff, Admin}.
* Optional items D6 (audit log, concurrency token, idempotency keys) only if approved.
* `AddAWSLambdaHosting` wired, so the same code runs on Kestrel locally and on Lambda.
* **G2:** API tests green; OpenAPI published in CI artifacts; the legacy UI still works against the same DB.

### P3 — Database spike
* Execute the DSQL exit criteria in `DATABASE_DESIGN.md` §5 in a throwaway dev cluster with synthetic data.
* **G3:** decision recorded in `DATABASE_DESIGN.md` (DSQL or RDS MySQL) with measured numbers.

### P4 — Infrastructure + CI/CD (dev only)
* CDK (C#) stacks: Frontend (private S3 + CloudFront OAC + TLS), Api (HTTP API + Lambda + JWT authorizer, throttling), Auth (Cognito), Data (DSQL or RDS + VPC without NAT), Uploads (private S3, lifecycle 30 days), Observability (log retention 30 days, alarms, dashboard), Budget (alerts).
* GitHub Actions deploys with **OIDC** (short-lived role, no access keys in the repo).
* **G4:** dev environment deployed from CI; smoke tests pass; budget alert verified by test notification.

### P5 — New UI, module by module
Order (each a mini-release in dev, with its parity rows ticked):
1. Shell: login, layout, RTL, navigation by role, mobile bottom bar
2. Settings + areas, Drivers
3. Orders (day view, dialog, status buttons, filters, deep links)
4. Search
5. Import from PDF (presigned upload, preview, mapping memory, commit)
6. Settlement (close/reopen, carried balances, print/PDF, Excel)
7. Users
8. Home dashboard

* Each module: Playwright end-to-end tests (desktop + 390 px phone, Arabic RTL), accessibility checks (labels, focus, contrast), loading/empty/error/success states.
* **G5.n:** the module's rows in `FEATURE_PARITY_CHECKLIST.md` pass in dev; reviewed by you.

### P6 — Data migration tooling
* Loader + reconciliation report per `DATABASE_DESIGN.md` §7 (RDS path: dump/restore + same report).
* Rehearse twice on a copy of production data **inside your AWS dev account** (you provide the export; it is never shared in chat).
* **G6:** two consecutive rehearsals with 100% reconciliation (counts and money totals exact).

### P7 — Production and cutover
* Prod stack (separate from dev), deletion protection, backups on, restore test into dev, alarms routed to your email.
* UAT: you and staff run one full day (orders → import → settlement → Excel) in prod-like conditions.
* Cutover runbook (§3). **G7:** you approve go-live.

### P8 — Hypercare and decommission
* Daily check of alarms, errors and reconciliation for 2 weeks.
* Legacy app stays stopped but deployable for 30 days, then retired **only with your approval**.

---

## 3. Cutover runbook (summary)

| T | Step | Owner |
| --- | --- | --- |
| T-7 d | Final rehearsal; freeze feature changes | dev |
| T-1 d | Announce maintenance window (after the last settlement of the day) | you |
| T-0 | Close all settlements for the day in the legacy app | staff |
| T+0:00 | Put legacy app in read-only/maintenance; take final backup | dev |
| T+0:10 | Run loader (DSQL) or restore (RDS); run reconciliation | dev |
| T+0:30 | Smoke tests in prod; you verify 3 known days and settlements | you + dev |
| T+0:45 | Switch DNS / share the new URL; staff log in (Cognito, new passwords) | you |
| Go/no-go at each step: any failure → rollback | | |

---

## 4. Rollback strategy

| When | Rollback |
| --- | --- |
| P0–P2 | Git revert; legacy app unaffected (no schema change) |
| P4–P5 | Dev environment only; destroy and redeploy from code |
| During cutover (before staff use the new system) | Re-open the legacy app (data untouched, writes were frozen); point DNS back |
| After go-live, first 30 days | Export from the new DB → import into legacy MySQL using the reverse of the loader (prepared and tested in P6). Data entered after go-live is preserved by this export |
| Infrastructure | CDK stacks are versioned; previous release redeployed by re-running the prior pipeline run |

---

## 5. AWS access model (what we will need from you, and when)

Nothing is needed for this discovery phase. From P4:

1. **Secure the account first:** MFA on the root user, then stop using root.
2. Create an admin user through **IAM Identity Center** for yourself.
3. Set an **AWS Budget** with email alerts (for example $10 and $20) before deploying anything.
4. Deployments run from **GitHub Actions via OIDC**: you run one small bootstrap template that creates a deploy role trusted only by your repository; no access keys are created or shared.
5. Upgrade from the Free plan to the Paid plan before production (the Free plan ends after 6 months or when credits are used, and restricts some services).

**Never paste passwords, access keys or customer data into chat.** I will give you commands to run; you run them in your own terminal or console.

---

## 6. Acceptance criteria (overall)

* Every row in `FEATURE_PARITY_CHECKLIST.md` passes in production-like dev and in prod smoke tests.
* Money reconciliation after migration is exact (counts and sums per day, per driver, per settlement).
* p95 API latency < 500 ms warm; cold start < 3 s [to be measured].
* No secrets in the repository; CI uses OIDC; logs contain no customer PII.
* Restore from backup rehearsed successfully.
* Monthly AWS cost tracked by Budgets within the approved estimate.

---

## 7. Dependencies and inputs

| Input | Needed by |
| --- | --- |
| Approval of this plan and decisions D1–D7 (`TARGET_ARCHITECTURE.md` §1) | P0 |
| Answers to Q1–Q9 (`AS_IS_ARCHITECTURE.md` §9) | P0–P3 |
| GitHub repository access for CI (or you push the branch) | P0 |
| AWS account secured + budget + bootstrap role | P4 |
| Domain name and DNS access | P4 (dev can use the default CloudFront URL) |
| Production data export (for rehearsals, kept in AWS) | P6 |
| A user-acceptance day with staff | P7 |
