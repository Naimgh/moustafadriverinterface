# Delivery Tracker API (v1)

Project: `src/DeliveryTracker.Api`. Base path: `/api/v1`. JSON. Business rules come from `DeliveryTracker.Core`
(the same code the Blazor app uses), so both always behave the same.

## Run locally

```powershell
cd src\DeliveryTracker.Api
copy ..\DeliveryTracker.Web\appsettings.Development.json .   # same MySQL connection
dotnet run
```

* API: https://localhost:7090 (http://localhost:5090)
* OpenAPI document (Development only): https://localhost:7090/openapi/v1.json
* Health: `GET /health`

## Conventions

| Topic | Rule |
| --- | --- |
| Days | `yyyy-MM-dd`, the business day in the settings time zone. Omitted `date` = today |
| Timestamps | UTC ISO-8601 (`createdAt`, `deliveredAt`, `settledAt`) |
| Money | JSON number with 2 decimals |
| Order status | `"Assigned"`, `"Delivered"`, `"Returned"` |
| Errors | RFC 9457 Problem Details; the user-facing Arabic message is in `detail` |
| 400 | a rule was broken (missing field, short phone, duplicate name, …) |
| 401 | not signed in / wrong password / locked account |
| 403 | admin only |
| 409 | conflict: the driver's day is closed (orders locked), already closed, a later day is closed, or someone else changed the order (old `version`) |
| 422 | the same `Idempotency-Key` was sent with a different request |

## Security

* Sign-in uses the same ASP.NET Identity accounts as the Blazor app. Cookie `dt_auth`: `Secure`, `HttpOnly`, `SameSite=Strict`.
  The React app and the API are served from one address, so no CORS is needed.
* **Every POST/PUT/PATCH/DELETE needs the header `X-XSRF-TOKEN`.** Get it from `GET /api/v1/antiforgery`
  at start, **and again after login, setup and logout**.
* Login and setup: 10 tries per minute per IP, plus the account lockout (5 wrong passwords → 5 minutes).
* Admin-only endpoints are checked twice: by the endpoint policy and inside the Core services.
* Unexpected errors return a generic message; details go only to the server log, without customer data.

## Endpoints

| Method | Path | Who | Notes |
| --- | --- | --- | --- |
| GET | `/antiforgery` | anyone | `{ token }` for `X-XSRF-TOKEN` |
| GET | `/auth/setup-status` | anyone | `{ needsSetup, needsSetupKey, setupDisabled }` |
| POST | `/auth/setup` | anyone, once | `{ fullName, userName, password, setupKey }`: first admin, signs in. On AWS `setupKey` is the one-time key from SSM Parameter Store (see AWS_SETUP.md); not needed locally |
| POST | `/auth/login` | anyone | `{ userName, password, rememberMe }` |
| POST | `/auth/logout` | signed in | |
| GET | `/me` | signed in | user, `isAdmin`, today, settings |
| GET | `/dashboard?date=` | signed in | day summary |
| GET | `/orders?date=&driverId=&status=` | signed in | whole day, newest first |
| GET | `/orders/search?text=&areaId=&driverId=&status=&from=&to=&limit=` | signed in | all days; `limit` ≤ 200; totals cover all matches |
| POST | `/orders` | signed in | new order (starts as Assigned); **201** `{ id }`; supports `Idempotency-Key` |
| PUT | `/orders/{id}` | signed in | full edit; send the order's `status` and the `version` you loaded |
| PATCH | `/orders/{id}/status` | signed in | `{ status, version }` |
| DELETE | `/orders/{id}` | signed in | |
| GET | `/drivers` | signed in | |
| POST / PUT `{id}` / PATCH `{id}/active` / DELETE `{id}` | `/drivers` | admin | |
| GET | `/areas?activeOnly=` | signed in | |
| POST / PUT `{id}` / PATCH `{id}/active` / DELETE `{id}` | `/areas` | admin | |
| GET | `/settings` | signed in | |
| PUT | `/settings` | admin | |
| GET | `/settlements?date=` | signed in | one row per driver |
| POST | `/settlements` | admin | `{ driverId, day, amountReceived, notes }`; "settled by" = signed-in user |
| DELETE | `/settlements/{driverId}/{day}` | admin | reopen; latest settlement only |
| GET | `/settlements/export?date=` | signed in | `.xlsx` |
| POST | `/imports/parse` | signed in | multipart, field `files` (≤ 10 PDFs, ≤ 5 MB each); nothing saved |
| POST | `/imports/commit` | signed in | `{ rows: [{ row, orderDate, areaId | newAreaName, driverId }], remember }`; new areas need admin; supports `Idempotency-Key` |
| GET / POST / PUT `{id}` / DELETE `{id}` | `/users` | admin | |
| POST | `/users/{id}/reset-password` | admin | `{ password }` |
| PATCH | `/users/{id}/disabled` | admin | `{ disabled }` |
| GET | `/audit?entity=&entityId=&from=&to=&limit=` | admin | who changed what: `Order` (id) or `Settlement` (`driverId/yyyy-MM-dd`) |

## Safe edits and retries

* **Versions.** Every order has a `version` (starts at 1, +1 on every change). Send the version you loaded with PUT and
  PATCH status. If someone changed the order meanwhile you get **409** and nothing is overwritten: reload and try again.
  `version: 0` skips the check.
* **Idempotency-Key.** For `POST /orders` and `POST /imports/commit`, send a unique `Idempotency-Key` header (a new GUID per
  user action, reused on retries). A retry returns the first answer and never saves twice. Keys are kept 24 hours.
  Failed calls are not remembered, so a corrected request may reuse the key.
* **Audit log.** Creating, editing, changing status and deleting orders, and closing and reopening days are recorded with
  the user and the before/after values, in the same database save as the change itself.

## Not yet (planned)

* On AWS (P4): Data Protection keys stored in the database (shared by all Lambda instances), PDF upload through S3,
  DSQL instead of MySQL (P3).
