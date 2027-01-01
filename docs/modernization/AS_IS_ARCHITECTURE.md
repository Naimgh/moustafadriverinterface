# AS-IS Architecture — Delivery Tracker

Status: Phase 1 discovery (read-only). Date: 2026-12-26.
Scope: every source file in this repository was read. No application code was changed.

All paths are relative to `src/DeliveryTracker.Web/` unless they start with `deploy/` or `docs/`.
**[V]** = verified in code. **[A]** = assumption. **[?]** = unknown, needs input.

---

## 1. Summary

| Item | Finding | Evidence |
| --- | --- | --- |
| App type | **Blazor Web App, Interactive Server render mode** (not Razor Pages, not MVC, no `.cshtml` files) [V] | `Program.cs:19` `AddInteractiveServerComponents()`, `Program.cs:175`, `Components/App.razor:34-35` |
| Runtime | .NET 10, C# 14, nullable enabled [V] | `DeliveryTracker.Web.csproj` `<TargetFramework>net10.0` |
| Projects | One project, one assembly; no test project [V] | `DeliveryTracker.slnx`, repo tree |
| Size | ~5,100 lines of C#/Razor (services, pages, dialogs, endpoints, `Program.cs`) [V] | `wc -l` over sources |
| UI library | MudBlazor 8.x, Arabic RTL, Cairo font [V] | `.csproj`, `Components/App.razor` (`lang="ar" dir="rtl"`) |
| Data access | EF Core 10 code-first, `IDbContextFactory<AppDbContext>` per operation [V] | `Program.cs` `AddDbContextFactory`, all services |
| Database | MySQL 8 via `MySql.EntityFrameworkCore` (Oracle provider) [V] | `.csproj`, `Program.cs` `UseMySQL` |
| Auth | ASP.NET Core Identity, cookie auth, roles `Admin` / `Staff` [V] | `Program.cs:40-80`, `Services/AppRoles.cs` |
| Hosting (planned) | Single Ubuntu VPS (Hetzner) with nginx, systemd, local MySQL, nightly `mysqldump` [V] scripts exist; [?] whether it is live yet | `deploy/*`, `DEPLOY.md` |
| Tests | **None** [V] | no test project |
| CI/CD | None; manual `deploy/publish.ps1` [V] | `deploy/publish.ps1` |

**Important correction to the modernization brief:** the brief assumes Razor/CSHTML. The app is
Blazor Server, which keeps a live SignalR (WebSocket) circuit per browser tab. That model **cannot run
on AWS Lambda**, so the UI must be rebuilt as a static client (React per the brief, or Blazor
WebAssembly) on top of a JSON API. See `TARGET_ARCHITECTURE.md`.

---

## 2. Component map

```
Browser ── HTTPS/WebSocket ──> nginx ──> ASP.NET Core (Kestrel, 127.0.0.1:5000)
                                           ├─ Razor components (Interactive Server)  Components/Pages, Components/Shared
                                           ├─ Static SSR account pages               Components/Account (*.razor)
                                           ├─ Minimal API endpoints                  Components/Account/AccountEndpoints.cs, Exports/ExportEndpoints.cs
                                           ├─ Services (business rules)              Services/*.cs, Services/Import/*.cs
                                           └─ EF Core AppDbContext (+Identity)       Data/AppDbContext.cs
                                                     │
                                                   MySQL 8 (delivery_tracker)
```

### 2.1 Pages (routes)

All pages under `Components/Pages` require login through `Components/Pages/_Imports.razor:2` `@attribute [Authorize]`.

| Route | File | Roles | Purpose |
| --- | --- | --- | --- |
| `/` | `Components/Pages/Home.razor` | any user | Today's counts and net owed; DB health message |
| `/orders` | `Components/Pages/Orders.razor` | any user | Day view: add/edit/delete orders, status buttons, filters; query params `date`, `q`, `driver` |
| `/import` | `Components/Pages/ImportOrders.razor` | any user (new-area creation shown to Admin only, `ImportOrders.razor:161`) | Upload Bolt Drop PDFs, map drivers/areas, import |
| `/search` | `Components/Pages/Search.razor` | any user | Cross-day search |
| `/settlements` | `Components/Pages/Settlements.razor` | any user; close/reopen buttons Admin only (`Settlements.razor:185,196`) | Daily settlement, print, Excel |
| `/drivers` | `Components/Pages/Drivers.razor` | Admin (`Drivers.razor:2`) | Driver CRUD |
| `/users` | `Components/Pages/Users.razor` | Admin (`Users.razor:2`) | User management |
| `/settings` | `Components/Pages/Settings.razor` | Admin (`Settings.razor:2`) | Company, currency, default commission, time zone, areas (`Components/Shared/AreasManager.razor`) |
| `/account/login`, `/account/setup`, `/account/denied` | `Components/Account/*.razor` | anonymous | Static SSR forms (`App.razor:34-35` sets no interactivity under `/account`) |
| `/not-found`, `/Error` | `Components/Pages/NotFound.razor`, `Error.razor` | anonymous | Error pages |

### 2.2 Non-UI endpoints

| Method + path | File | Auth | Notes |
| --- | --- | --- | --- |
| `POST /account/signin` | `Components/Account/AccountEndpoints.cs:20` | anonymous + antiforgery (`:94`) | `PasswordSignInAsync`, lockout on failure; local-only return URLs (`:104`) |
| `POST /account/create-admin` | `AccountEndpoints.cs:41` | anonymous, only while no users exist | Creates first Admin |
| `POST /account/logout` | `AccountEndpoints.cs:78` | antiforgery | Sign out |
| `GET /export/settlement?date=` | `Exports/ExportEndpoints.cs:16,34` | any authenticated user | ClosedXML workbook, 2 sheets |

### 2.3 Services (business logic)

| Service | File | Public operations |
| --- | --- | --- |
| `OrderService` | `Services/OrderService.cs` | `GetForDayAsync` (:83), `GetDaySummaryAsync` (:95), `SearchAsync` (:108), `SaveAsync` (:157), `SetStatusAsync` (:221), `DeleteAsync` (:233); also `DaySummary`, `OrderStatusInfo`, `OrderSearchCriteria` |
| `SettlementService` | `Services/SettlementService.cs` | `GetDayAsync` (:40), `SettleAsync` (:104), `ReopenAsync` (:163), `IsLockedAsync` (:180), `GetSettledDriverIdsAsync` (:187) |
| `DriverService` | `Services/DriverService.cs` | `GetAllAsync`, `SaveAsync`, `SetActiveAsync`, `DeleteAsync`, `NormalizePhone` (:85) |
| `AreaService` | `Services/AreaService.cs` | `GetAllAsync`, `SaveAsync`, `SetActiveAsync`, `DeleteAsync` |
| `SettingsService` | `Services/SettingsService.cs` | `GetAsync`, `SaveAsync` (key/value table) |
| `UserService` | `Services/UserService.cs` | roles, create/update/reset/disable/delete users; last-admin guard (:95,157,175) |
| `ImportService` | `Services/Import/ImportService.cs` | area/driver matching with memory, duplicate detection, import via `OrderService.SaveAsync` |
| `TaskListPdfParser` | `Services/Import/TaskListPdfParser.cs` | PdfPig word-position table parser, footer check (:166) |
| `AppClock` | `Services/AppClock.cs` | process-wide time zone (static mutable state) |

---

## 3. User journeys (actual behaviour)

There are **no customer-facing or driver-facing flows** [V]. Only office staff log in. Drivers and
customers appear as data. There is **no payment processing or payment gateway** [V]: drivers collect
cash, and the system records it.

1. **First run:** no users → `/account/login` redirects to `/account/setup` → first Admin created.
2. **Daily setup (Admin):** maintain drivers (`/drivers`) and areas (`/settings`).
3. **Order intake (Staff/Admin):** manual entry with "save and add another" (`Components/Shared/OrderDialog.razor`) or PDF import (`/import`).
4. **Delivery tracking:** one-tap Delivered / Returned / Undo on `/orders`.
5. **Search:** cross-day lookup, customer history, deep link back to `/orders?date=&q=`.
6. **End of day (Admin):** `/settlements` → Close per driver (amount received) → orders lock → print / Excel.
7. **Corrections (Admin):** Reopen latest settlement → edit orders → close again.

---

## 4. Business rules (verified)

### 4.1 Orders
| Rule | Evidence |
| --- | --- |
| Phone normalized (digits, leading `+`, Arabic-Indic digits converted); at least 6 digits | `DriverService.cs:85`, `OrderService.cs:160` |
| Area and driver required and must exist; amount ≥ 0 | `OrderService.cs:161-169` |
| A new order cannot go to a paused driver | `OrderService.SaveAsync` |
| Commission is **copied from the driver at assignment** (`CommissionPerOrder ?? DefaultDeliveryFee`) and recomputed only when the driver changes | `OrderService.cs:176-213` |
| Orders of a settled driver/day cannot be created, edited, re-statused or deleted | `OrderService.cs:172,193,226`, `SettlementService.IsLockedAsync` (:180) |
| Status set: Assigned(1) → Delivered(2) / Returned(3); **any status can be set from any other** (no state machine); `DeliveredAt` set on Delivered, cleared otherwise | `Data/Entities/Order.cs`, `OrderService.ApplyStatus` (:247) |
| Search: phone `LIKE %digits%` when ≥3 digits, else name/reference; newest 200; totals over all matches | `OrderService.cs:108-150` |

### 4.2 Settlement (money)
| Rule | Evidence |
| --- | --- |
| Day net = Σ amount (Delivered) − Σ commission (Delivered); Returned count for nothing | `OrderService.DaySummary` |
| Due = day net + balance carried from the driver's latest earlier settlement | `SettlementService.cs:128` |
| Balance = due − amount received; carried forward (positive = driver owes, negative = credit) | `SettlementService.cs:141` |
| Cannot close while any order is Assigned | `SettlementService.cs:119` |
| Days must be closed in order (no close if a later settlement exists) | `SettlementService.cs:114` |
| One settlement per driver per day (unique index; concurrent close returns a friendly error) | `AppDbContext.cs` index, `SettlementService.cs:151` |
| Only the latest settlement can be reopened | `SettlementService.cs:171` |
| Close/Reopen is Admin-only **in the UI only** (service has no role check) | `Settlements.razor:185,196` |

### 4.3 Reference data and users
| Rule | Evidence |
| --- | --- |
| Driver phone unique; area name unique; alias `(Kind, Text)` unique | `Migrations/AppDbContextModelSnapshot.cs:153,191,218` |
| Drivers/areas with history cannot be deleted (Restrict FKs + service checks) | `AppDbContext.cs:86-87,109`, `DriverService.DeleteAsync`, `AreaService.DeleteAsync` |
| Password ≥ 6 chars; lockout 5 attempts / 5 min; cookie 14 days sliding; sessions revalidated every 5 min | `Program.cs:46,54,75,80`, `IdentityRevalidatingAuthenticationStateProvider.cs:20` |
| Cannot disable/delete self; cannot remove last active Admin | `UserService.cs:95,148-175` |

### 4.4 PDF import
| Rule | Evidence |
| --- | --- |
| Reads Bolt Drop "Task List" PDFs; columns found from header positions; multi-line cells merged; date from first `d/M/yyyy` token | `TaskListPdfParser.cs:53-170` |
| Warns if footer `Order Count` / `Total Payments` disagree with parsed rows | `TaskListPdfParser.cs:166` |
| Driver match: alias → exact name → unique prefix; area match: alias → exact name | `ImportService.cs:24-90` |
| Duplicate = Issue Num already stored as `Order.Reference` (any day) | `ImportService.GetExistingReferencesAsync` |
| Upload limit 20 MB per file | `ImportOrders.razor:304,401` |

### 4.5 Time
"Today" is computed in the configured time zone (default `Asia/Beirut`), not server time. `AppClock` is a static
singleton set at startup and on settings save (`Services/AppClock.cs`, `Program.cs`).

---

## 5. Data access

* **No raw SQL, no explicit transactions, no stored procedures** [V] (`grep` for `FromSql|ExecuteSql|BeginTransaction` → none).
* Each operation = one `DbContext` + one `SaveChangesAsync` (implicit transaction).
* Settlement race protection relies on the unique index `(DriverId, Day)`.
* No optimistic-concurrency tokens; last write wins on orders [V].
* Schema owned by 5 EF migrations, applied at startup when `Database:MigrateOnStartup` is true (`Program.cs:129`).
* `Home.razor` reads `AppDbContext` directly (bypasses services) [V] — minor layering debt.

Full schema: `DATABASE_DESIGN.md` §1.

---

## 6. Integrations, jobs, files

| Kind | Finding |
| --- | --- |
| External APIs | None [V] |
| Payments | None [V] |
| Email / SMS | None [V] |
| Scheduled jobs | None inside the app [V]. Server cron: nightly `mysqldump` at 03:00, 14-day retention (`deploy/setup-server.sh:98`, `deploy/backup.sh:6`) |
| File input | PDF upload processed in memory; not stored [V] |
| File output | Excel export generated in memory; browser print for PDF [V] |
| Secrets | Server env file `/etc/deliverytracker/env` (root-only); dev password in git-ignored `appsettings.Development.json` [V] |
| Data protection keys | File system (`Program.cs:91`) [V] |

---

## 7. Security observations

| # | Finding | Severity | Evidence |
| --- | --- | --- | --- |
| S1 | Role checks for settlement close/reopen and area creation during import live in the UI only. Safe today (Blazor Server only invokes handlers for rendered buttons) but **must move into the API** | Medium in target | `Settlements.razor:185,196`, `ImportOrders.razor:161`, `SettlementService.SettleAsync` |
| S2 | No audit trail for order edits/deletes (only `SettledBy` on settlements) | Medium | entities |
| S3 | Any status → any status allowed; no server-side transition rules | Low | `OrderService.ApplyStatus` |
| S4 | No rate limiting beyond Identity lockout | Low | `Program.cs` |
| S5 | No automated tests; regressions are only caught manually | High (process) | repo |
| S6 | Static mutable `AppClock` shared by all requests | Low | `Services/AppClock.cs` |
| S7 | Service layer references MudBlazor (`OrderStatusInfo.ColorOf`) — UI coupling | Low (debt) | `OrderService.cs:4,49-50` |

Good practices already present: hashed passwords, lockout, antiforgery on all form posts, local-only redirects,
restricted FKs, unique constraints for business keys, secrets outside source control.

---

## 8. Deployment assumptions (current)

Single VPS, nginx reverse proxy with WebSockets, systemd service, self-contained `linux-x64` publish,
`MigrateOnStartup=true`, forwarded headers when `ReverseProxy:Enabled` (`Program.cs:106-119`).
Cost planned ≈ €6–8/month (Hetzner) — see `AWS_COST_ESTIMATION.md` §6 for comparison.

---

## 9. Unknowns — information needed from you

| # | Question | Why it matters |
| --- | --- | --- |
| Q1 | Is the app live with real data? Where (your PC, Hetzner)? Since when? | Decides whether we migrate data or start clean |
| Q2 | Approximate data volume now (orders, drivers, users) | Sizing, migration rehearsal |
| Q3 | Will drivers or customers ever log in? | Auth model, cost, API surface |
| Q4 | Any planned payment, SMS/WhatsApp, or courier-platform integration? | Brief mentions payments; none exist today |
| Q5 | Domain name for the app? | CloudFront certificate, Cognito URLs |
| Q6 | Preferred AWS Region / data-residency constraints? | Default proposed: `eu-central-1` (Frankfurt) |
| Q7 | Monthly budget ceiling (hard limit)? | DB choice |
| Q8 | Do you have a sanitized sample database or will we generate fixtures? | Tests, reconciliation |
| Q9 | React (as in the brief) or Blazor WebAssembly for the new UI? | Effort and code reuse (see `TARGET_ARCHITECTURE.md` §3) |
