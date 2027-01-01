using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Amazon;
using Amazon.DSQL.Util;
using DeliveryTracker.Core.Data;
using DeliveryTracker.Core.Data.Entities;
using DeliveryTracker.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

// Usage: DeliveryTracker.Bench --endpoint <host> [--region eu-central-1] [--orders 200000] [--report bench-report.md] [--window bench-window.txt]
var opt = new Dictionary<string, string>();
for (var i = 0; i + 1 < args.Length; i += 2) opt[args[i].TrimStart('-')] = args[i + 1];
var endpoint = opt["endpoint"];
var region = RegionEndpoint.GetBySystemName(opt.GetValueOrDefault("region", "eu-central-1"));
var orderCount = int.Parse(opt.GetValueOrDefault("orders", "200000"), CultureInfo.InvariantCulture);
var reportPath = opt.GetValueOrDefault("report", "bench-report.md");
var windowPath = opt.GetValueOrDefault("window", "bench-window.txt");
var report = new StringBuilder();
void Say(string line) { Console.WriteLine(line); report.AppendLine(line); }

var connectionString = new NpgsqlConnectionStringBuilder
{
    Host = endpoint, Port = 5432, Database = "postgres", Username = "admin",
    SslMode = SslMode.VerifyFull, NoResetOnClose = true, Timeout = 30, CommandTimeout = 120,
}.ConnectionString;

// Tokens last 15 minutes: renew them for new connections during the long run
await using var dataSource = new NpgsqlDataSourceBuilder(connectionString)
    .UsePeriodicPasswordProvider(
        (_, _) => ValueTask.FromResult(DSQLAuthTokenGenerator.GenerateDbConnectAdminAuthToken(region, endpoint)),
        TimeSpan.FromMinutes(10), TimeSpan.FromSeconds(5))
    .Build();
await using var admin = await dataSource.OpenConnectionAsync();

// ---------- 1) schema ----------
if (!await DsqlSchema.ExistsAsync(admin))
    await DsqlSchema.CreateAsync(admin, DsqlSchema.CreateScript(), _ => { });

// ---------- 2) synthetic data (no real names or numbers) ----------
var random = new Random(42);
var firstDay = new DateTime(2022, 1, 1);
var days = Math.Max(1, orderCount / 100); // about 100 orders a day, like the business
var lastDay = firstDay.AddDays(days - 1);
string[] first = ["Ali", "Sara", "Omar", "Rana", "Hadi", "Lina", "Karim", "Maya", "Samir", "Nour", "Ziad", "Dana"];
string[] last = ["Test", "Demo", "Sample", "Fake", "Mock", "Trial"];

async Task ExecAsync(string sql)
{
    await using var c = new NpgsqlCommand(sql, admin);
    await c.ExecuteNonQueryAsync();
}

// Start from empty business tables (the test run before this one leaves a few rows behind)
foreach (var table in new[] { "AuditLog", "IdempotencyRecords", "Orders", "Settlements", "ImportAliases", "Drivers", "Areas" })
    await ExecAsync($"DELETE FROM \"{table}\"");

var load = Stopwatch.StartNew();
var areaRows = string.Join(",", Enumerable.Range(1, 30).Select(i => $"('Area {i:00}', true)"));
await ExecAsync($"INSERT INTO \"Areas\" (\"Name\", \"IsActive\") VALUES {areaRows}");
var driverRows = string.Join(",", Enumerable.Range(1, 10).Select(i =>
    $"('Driver {i:00}', '7000{i:0000}', NULL, NULL, true, now())"));
await ExecAsync($"INSERT INTO \"Drivers\" (\"Name\", \"Phone\", \"Notes\", \"CommissionPerOrder\", \"IsActive\", \"CreatedAt\") VALUES {driverRows}");
var areaIds = await IdsAsync("Areas");
var driverIds = await IdsAsync("Drivers");

const int batch = 1000; // DSQL: at most 3,000 rows per transaction
for (var start = 0; start < orderCount; start += batch)
{
    var rows = new StringBuilder();
    for (var i = start; i < Math.Min(orderCount, start + batch); i++)
    {
        var day = firstDay.AddDays(i / 100);
        var status = random.Next(100) < 88 ? 2 : 3; // past days: delivered or returned
        var amount = Math.Round(5 + random.NextDouble() * 60, 2).ToString(CultureInfo.InvariantCulture);
        var name = $"{first[random.Next(first.Length)]} {last[random.Next(last.Length)]}";
        var phone = $"7{random.Next(0, 9999999):0000000}";
        if (rows.Length > 0) rows.Append(',');
        rows.Append(CultureInfo.InvariantCulture, $"('{day:yyyy-MM-dd}','{100000 + i}','{name}','{phone}',{areaIds[random.Next(areaIds.Count)]},'Street {random.Next(1, 300)}',{amount},{driverIds[random.Next(driverIds.Count)]},{status},1.50,NULL,now(),{(status == 2 ? "now()" : "NULL")},1)");
    }
    await ExecAsync("INSERT INTO \"Orders\" (\"OrderDate\",\"Reference\",\"CustomerName\",\"CustomerPhone\",\"AreaId\",\"Address\",\"Amount\",\"DriverId\",\"Status\",\"Commission\",\"Notes\",\"CreatedAt\",\"DeliveredAt\",\"Version\") VALUES " + rows);
}

// One settlement per driver per day, except the last day (so it can be settled in the busy day)
var settlementRows = new List<string>();
foreach (var d in driverIds)
    for (var day = firstDay; day < lastDay; day = day.AddDays(1))
        settlementRows.Add($"({d},'{day:yyyy-MM-dd}',9,1,120.00,13.50,0,106.50,106.50,0,NULL,now(),'bench')");
foreach (var chunk in settlementRows.Chunk(batch))
    await ExecAsync("INSERT INTO \"Settlements\" (\"DriverId\",\"Day\",\"DeliveredCount\",\"ReturnedCount\",\"CollectedAmount\",\"Commission\",\"PreviousBalance\",\"AmountDue\",\"AmountReceived\",\"Balance\",\"Notes\",\"SettledAt\",\"SettledBy\") VALUES " + string.Join(",", chunk));
Say($"## DSQL speed and cost test\n\n* Loaded {orderCount:N0} orders over {days:N0} days, {settlementRows.Count:N0} settlements, in {load.Elapsed.TotalSeconds:N0} s");

// Fresh statistics, so the planner knows the tables are big and uses the indexes
foreach (var table in new[] { "Orders", "Settlements", "Drivers", "Areas" })
{
    try
    {
        await using var analyze = new NpgsqlCommand($"ANALYZE \"{table}\"", admin) { CommandTimeout = 600 };
        await analyze.ExecuteNonQueryAsync();
    }
    catch (PostgresException ex)
    {
        Say($"* ANALYZE {table} not possible: {ex.MessageText}");
    }
}

// ---------- 3) the app's real queries, timed on the server ----------
var capture = new CaptureCommands();
var options = new DbContextOptionsBuilder<AppDbContext>()
    .UseNpgsql(dataSource)
    .AddInterceptors(new DsqlTransactionInterceptor(), capture)
    .Options;
var factory = new Factory(options);
var user = new BenchUser();
var clock = new ZonedClock();
var settings = new SettingsService(factory, clock, user);
var orders = new OrderService(factory, settings, user);
var settlements = new SettlementService(factory, user);

var probe = lastDay.AddDays(-30);
var scenarios = new (string Name, Func<Task> Run)[]
{
    ("AP1 orders of one day", () => orders.GetForDayAsync(probe)),
    ("AP2 day summary", () => orders.GetDaySummaryAsync(probe)),
    ("AP4 search: part of a phone number", () => orders.SearchAsync(new OrderSearchCriteria { Text = "2345" })),
    ("AP4 search: part of a name", () => orders.SearchAsync(new OrderSearchCriteria { Text = "rana" })),
    ("AP4 search: driver + status + 30 days", () => orders.SearchAsync(new OrderSearchCriteria
        { DriverId = driverIds[0], Status = OrderStatus.Delivered, From = probe.AddDays(-30), To = probe })),
    ("AP5 settlement page of one day", () => settlements.GetDayAsync(probe)),
};

Say("\n| Query (app's real SQL) | DB time p50 | DB time p95 | statements |\n| --- | --- | --- | --- |");
foreach (var (name, run) in scenarios)
{
    var totals = new List<double>();
    var statements = 0;
    var planShown = false;
    for (var round = 0; round < 12; round++)
    {
        capture.Clear();
        await run();
        statements = capture.Commands.Count;
        double total = 0;
        foreach (var command in capture.Commands) total += await ExplainAsync(command, showPlan: !planShown ? name : null);
        planShown = true;
        if (round > 1) totals.Add(total); // first rounds warm the caches
    }
    totals.Sort();
    Say($"| {name} | {Percentile(totals, 0.5):N1} ms | {Percentile(totals, 0.95):N1} ms | {statements} |");
}

// ---------- 4) one simulated busy day through the real services ----------
await Task.Delay(TimeSpan.FromSeconds(70)); // keep the busy day in its own CloudWatch minutes
var dayStart = DateTime.UtcNow;
var today = lastDay.AddDays(1);
var created = new List<int>();
for (var i = 0; i < 100; i++)
{
    var order = new Order
    {
        OrderDate = today, CustomerPhone = $"71{random.Next(0, 999999):000000}", CustomerName = "Busy Day",
        AreaId = areaIds[random.Next(areaIds.Count)], DriverId = driverIds[i % driverIds.Count], Amount = 20m,
    };
    if (await orders.SaveAsync(order) is { } error) throw new InvalidOperationException(error);
    created.Add(order.Id);
    if (i % 2 == 0) await orders.GetForDayAsync(today); // staff refresh the day list
}
foreach (var id in created) await orders.SetStatusAsync(id, random.Next(10) < 9 ? OrderStatus.Delivered : OrderStatus.Returned);
for (var i = 0; i < 100; i++) await orders.GetForDayAsync(today);
for (var i = 0; i < 30; i++) await orders.SearchAsync(new OrderSearchCriteria { Text = $"{random.Next(100, 999)}" });
for (var i = 0; i < 20; i++) await settlements.GetDayAsync(today);
foreach (var d in driverIds) await settlements.SettleAsync(d, today, 150m, null);
var dayEnd = DateTime.UtcNow;
Say($"\n* Busy day simulated: 100 new orders, 100 status changes, 150 day-list views, 30 searches, 20 settlement views, " +
    $"10 settlements, from {dayStart:HH:mm:ss} to {dayEnd:HH:mm:ss} UTC ({(dayEnd - dayStart).TotalSeconds:N0} s)");

await File.WriteAllTextAsync(windowPath, $"{dayStart:yyyy-MM-ddTHH:mm:ssZ} {dayEnd:yyyy-MM-ddTHH:mm:ssZ}");
await File.WriteAllTextAsync(reportPath, report.ToString());
return 0;

async Task<List<int>> IdsAsync(string table)
{
    var ids = new List<int>();
    await using var c = new NpgsqlCommand($"SELECT \"Id\" FROM \"{table}\" ORDER BY \"Id\"", admin);
    await using var r = await c.ExecuteReaderAsync();
    while (await r.ReadAsync()) ids.Add(Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture));
    return ids;
}

async Task<double> ExplainAsync(CapturedCommand command, string? showPlan = null)
{
    await using var c = new NpgsqlCommand("EXPLAIN ANALYZE " + command.Sql, admin);
    if (showPlan is not null) Console.WriteLine($"PLAN [{showPlan}]");
    foreach (var p in command.Parameters) c.Parameters.Add(p.Clone());
    double ms = 0;
    await using var r = await c.ExecuteReaderAsync();
    while (await r.ReadAsync())
    {
        var line = r.GetString(0);
        if (showPlan is not null) Console.WriteLine("PLAN   " + line);
        var m = Regex.Match(line, @"(Planning|Execution) Time: ([\d.]+) ms");
        if (m.Success) ms += double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
    }
    return ms;
}

static double Percentile(List<double> sorted, double p) =>
    sorted.Count == 0 ? 0 : sorted[Math.Min(sorted.Count - 1, (int)Math.Ceiling(p * sorted.Count) - 1)];

internal sealed record CapturedCommand(string Sql, List<NpgsqlParameter> Parameters);

/// <summary>Records the SELECT statements EF Core sends, with their parameter values.</summary>
internal sealed class CaptureCommands : DbCommandInterceptor
{
    public List<CapturedCommand> Commands { get; } = [];
    public void Clear() => Commands.Clear();

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        if (command.CommandText.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase))
            Commands.Add(new CapturedCommand(command.CommandText,
                command.Parameters.Cast<NpgsqlParameter>().Select(p => p.Clone()).ToList()));
        return ValueTask.FromResult(result);
    }
}

internal sealed class Factory(DbContextOptions<AppDbContext> options) : IDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext() => new(options);
}

internal sealed class BenchUser : ICurrentUser
{
    public Task<string?> GetUserNameAsync() => Task.FromResult<string?>("bench");
    public Task<bool> IsInRoleAsync(string role) => Task.FromResult(role == AppRoles.Admin);
}
