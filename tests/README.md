# Tests (phase P0)

These tests record how the app behaves **today** (orders, commission, locks, settlement and carried
balances, search, PDF import). During the move to AWS they must stay green: if one fails, a rule changed.

| Folder | What | Needs a database |
| --- | --- | --- |
| `Unit/` | phone cleanup, day totals, settlement row maths, time zone | no |
| `Import/` | PDF parser on a **fake** task list built in code (no real customer data) | no |
| `Data/` | services against a real MySQL test database | yes |

Without a test database, the `Data/` tests are reported as **skipped**, not failed.

## Run on your computer

1. Create an empty test database once, in MySQL Workbench or the MySQL command line, with the same MySQL user the app uses:

   ```sql
   CREATE DATABASE IF NOT EXISTS deliverytracker_tests CHARACTER SET utf8mb4;
   GRANT ALL PRIVILEGES ON deliverytracker_tests.* TO 'YOUR_MYSQL_USER'@'localhost';
   FLUSH PRIVILEGES;
   ```

2. Copy `DeliveryTracker.Tests/testsettings.example.json` to `DeliveryTracker.Tests/testsettings.local.json`
   and put in your MySQL user and password. This file is git-ignored: it never goes to GitHub.

3. From the solution folder:

   ```powershell
   dotnet test
   ```

Safety: the tests **delete everything** in the test database, so they refuse to run unless the database name contains `test`.
Your real `deliverytracker` database is never touched.

## In GitHub

`.github/workflows/ci.yml` runs the same tests on every push, with a temporary MySQL container.
