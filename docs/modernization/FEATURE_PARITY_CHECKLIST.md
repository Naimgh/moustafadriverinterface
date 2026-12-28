# Feature Parity Checklist — Delivery Tracker

Every row must pass on the new system before cutover. "Test" says how it is checked:
**unit** / **int** (service + real DB) / **api** (HTTP) / **e2e** (browser, Playwright) / **manual**.
Evidence refers to the current code (see `AS_IS_ARCHITECTURE.md`).

## A. Login and users

| # | Behaviour | Role | Test | Evidence | ✓ |
| --- | --- | --- | --- | --- | --- |
| A1 | First run with no users shows "create admin" setup | — | e2e | `AccountEndpoints.cs`, `Setup.razor` | ☐ |
| A2 | Login with user name + password; wrong password shows an Arabic error | all | e2e | `AccountEndpoints.cs:20` | ☐ |
| A3 | Lockout after repeated failures | all | int | `Program.cs:54` | ☐ |
| A4 | Disabled user cannot log in and is signed out within minutes | all | int/e2e | `UserService.cs:157`, revalidation | ☐ |
| A5 | Admin can create user (name, full name, role), reset password, change role, disable/enable | Admin | e2e | `Users.razor`, `UserService.cs` | ☐ |
| A6 | Cannot remove or disable the last active Admin | Admin | int | `UserService.cs:95,175` | ☐ |
| A7 | New-user dialog is not autofilled with the admin's credentials | Admin | manual | `UserDialog.razor` | ☐ |
| A8 | Logout | all | e2e | `AccountEndpoints.cs` | ☐ |
| A9 | Staff do not see Admin menu items **and the API rejects them (403)** | Staff | e2e + api | `NavItems.cs` + new policies | ☐ |

## B. Settings, areas, drivers

| # | Behaviour | Role | Test | Evidence | ✓ |
| --- | --- | --- | --- | --- | --- |
| B1 | Settings: company name, currency, default commission, time zone; saved and applied | Admin | int/e2e | `SettingsService`, `SettingKeys.cs` | ☐ |
| B2 | Time zone defines the business "today" | all | unit | `AppClock.cs` | ☐ |
| B3 | Areas: add, rename, activate/deactivate; name unique | Admin | int | `AreaService.cs` | ☐ |
| B4 | Area with orders cannot be deleted (only deactivated) | Admin | int | `AreaService.DeleteAsync` | ☐ |
| B5 | Drivers: add/edit name, phone (unique), notes, own commission or default | Admin | int/e2e | `DriverService.cs` | ☐ |
| B6 | Driver with history cannot be deleted; can be deactivated | Admin | int | `DriverService.DeleteAsync` | ☐ |
| B7 | Inactive drivers/areas hidden from new-order pickers but visible in history | all | e2e | pages | ☐ |

## C. Orders (daily)

| # | Behaviour | Role | Test | Evidence | ✓ |
| --- | --- | --- | --- | --- | --- |
| C1 | Day view with date picker, filters by driver and status, summary cards | all | e2e | `Orders.razor` | ☐ |
| C2 | Add/edit order: reference, customer, phone, area, address, amount, driver, notes; validation messages in Arabic | all | e2e/int | `OrderDialog.razor`, `OrderService.cs:160-169` | ☐ |
| C3 | Status Assigned / Delivered / Returned with quick buttons; `DeliveredAt` set and cleared | all | int | `OrderService.ApplyStatus :247` | ☐ |
| C4 | Commission = driver's own commission, else the default from settings. It is saved when the order is **given to a driver** (new order or driver changed), not when the settings change. Only **Delivered** orders count in money totals | all | unit/int | `OrderService.cs:176-213` | ☐ |
| C5 | Orders of a settled (driver, day) cannot be added, edited, status-changed or deleted | all | int | `OrderService.cs:172,193,226` | ☐ |
| C6 | Delete order with confirmation | all | e2e | `Orders.razor` | ☐ |
| C7 | Deep link from Home/Search to a day/driver | all | e2e | pages | ☐ |

## D. Search

| # | Behaviour | Role | Test | Evidence | ✓ |
| --- | --- | --- | --- | --- | --- |
| D1 | Search across all days by phone (substring), name or reference (substring, case-insensitive) | all | int | `OrderService.SearchAsync` | ☐ |
| D2 | Filters: area, driver, status, date range — any combination | all | int | same | ☐ |
| D3 | Newest first; first 200 shown (paging allowed); totals over **all** matches | all | int | same | ☐ |

## E. PDF import (Bolt Drop task list)

| # | Behaviour | Role | Test | Evidence | ✓ |
| --- | --- | --- | --- | --- | --- |
| E1 | Upload one or more PDFs; extract Issue Num, Customer, Cust Num, Cust Address, Payment, Driver | all | unit (golden, synthetic PDF) | `TaskListPdfParser.cs` | ☐ |
| E2 | Header detection ignores the title word "Driver" | all | unit | `TaskListPdfParser.cs:166` | ☐ |
| E3 | Parsed total equals the PDF footer total; mismatch warning | all | unit | sample: 34 rows / 1625.90 | ☐ |
| E4 | Preview grid: edit rows, choose area and driver, skip rows | all | e2e | `ImportOrders.razor` | ☐ |
| E5 | Area/driver auto-match by name and remembered aliases; new mapping remembered | all | int | `ImportService.Match*`, `RememberAsync` | ☐ |
| E6 | Duplicate references (already imported) flagged and skipped | all | int | `GetExistingReferencesAsync` | ☐ |
| E7 | Creating a new area from the import needs Admin | Admin | api | `ImportOrders.razor:304` (to be enforced server-side) | ☐ |
| E8 | Import date selectable; imported orders appear in that day | all | e2e | `ImportOrders.razor:161` | ☐ |

## F. Daily settlement

| # | Behaviour | Role | Test | Evidence | ✓ |
| --- | --- | --- | --- | --- | --- |
| F1 | Per driver for a day: delivered/returned counts, collected, commission, previous balance, amount due | all | int | `SettlementService.GetDayAsync` | ☐ |
| F2 | Amount due = collected − commission + previous balance (carried shortage/excess) | all | unit | `SettlementService.cs:141,151` | ☐ |
| F3 | Close day: enter amount received + notes; balance = due − received carried to next day | Admin | int | `SettleAsync :114-171` | ☐ |
| F3a | Cannot close a driver's day while any of their orders are still "Assigned" | Admin | int | `SettlementService.SettleAsync` | ☐ |
| F4 | Cannot settle if a later day is already settled; cannot settle twice | Admin | int | `SettlementService.cs:119,128` | ☐ |
| F5 | Reopen only the latest settlement of a driver; unlocks orders | Admin | int | `ReopenAsync` | ☐ |
| F6 | Records who settled and when | Admin | int | `SettledBy`, `SettledAt` | ☐ |
| F7 | Print / save as PDF (browser print layout, RTL) | all | manual | `Settlements.razor:185` | ☐ |
| F8 | Excel export of the day (summary + orders sheets), Arabic headers, numbers as numbers | all | api + manual | `ExportEndpoints.cs` | ☐ |

## G. Home dashboard and layout

| # | Behaviour | Role | Test | Evidence | ✓ |
| --- | --- | --- | --- | --- | --- |
| G1 | Today: totals, counts by status, per-driver progress | all | e2e | `Home.razor` | ☐ |
| G2 | Arabic RTL, Cairo font, works on phone (bottom navigation) and desktop (side menu) | all | e2e (390 px + 1280 px) | `MainLayout`, `BottomNav` | ☐ |
| G3 | Loading, empty, error and success messages on every page | all | e2e | — | ☐ |

## H. Non-functional

| # | Requirement | Test | ✓ |
| --- | --- | --- | --- |
| H1 | All money values exact to 2 decimals in UI, API, DB and Excel | unit/api | ☐ |
| H2 | Backups automatic; restore rehearsed | manual | ☐ |
| H3 | No secrets in repo; CI uses OIDC | CI check | ☐ |
| H4 | Logs contain no customer names, phones, addresses or tokens | review + test | ☐ |
| H5 | p95 API < 500 ms warm; cold start < 3 s | measured | ☐ |
| H6 | Data migrated with exact counts and totals | reconciliation report | ☐ |
