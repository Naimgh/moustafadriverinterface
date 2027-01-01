using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using DeliveryTracker.Core.Data;
using DeliveryTracker.Core.Data.Entities;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

// EF1002: the SQL below holds only table and column names from the app's own model and numbers, never user input.
#pragma warning disable EF1002

namespace DeliveryTracker.DataMove;

/// <summary>Thrown when the target already holds business data and --replace was not given.</summary>
public sealed class TargetNotEmptyException(string message) : Exception(message);

/// <summary>
/// Copies every table of the app from one database to another, keeping all ids, then proves the copy is exact.
/// Follows DATABASE_DESIGN.md §7: parents first, batches of at most 500 rows (DSQL allows 3,000 per transaction),
/// ids kept, auto-numbering restarted after the highest id. The source is only read, inside one snapshot.
/// Logs and reports hold table names, counts, ids and totals only: never names, phones or addresses.
/// </summary>
public sealed class DataMover(Action<string> log)
{
    public const int BatchSize = 500;

    /// <summary>Not moved: login-cookie keys belong to each environment, idempotency keys expire within a day.</summary>
    private static readonly Type[] NotMoved = [typeof(DataProtectionKey), typeof(IdempotencyRecord)];

    /// <summary>Tables that hold only setup rows in a new database (default settings, the two roles): replaced without --replace.</summary>
    private static readonly string[] SetupTables = ["Settings", "AspNetRoles"];

    /// <summary>The moved tables, parents before children.</summary>
    public static IReadOnlyList<IEntityType> Tables(AppDbContext db)
    {
        var types = db.Model.GetEntityTypes()
            .Where(t => !t.IsOwned() && t.FindPrimaryKey() is not null && !NotMoved.Contains(t.ClrType))
            .OrderBy(t => t.GetTableName(), StringComparer.Ordinal)
            .ToList();

        var ordered = new List<IEntityType>();
        var visiting = new HashSet<IEntityType>();
        void Visit(IEntityType type)
        {
            if (ordered.Contains(type)) return;
            if (!visiting.Add(type)) throw new InvalidOperationException($"Circular reference at {type.GetTableName()}");
            foreach (var parent in type.GetForeignKeys().Select(f => f.PrincipalEntityType).Where(p => p != type && types.Contains(p)))
                Visit(parent);
            visiting.Remove(type);
            ordered.Add(type);
        }
        foreach (var type in types) Visit(type);
        return ordered;
    }

    // ------------------------------------------------------------------ copy

    public async Task CopyAsync(Database from, Database to, bool replace)
    {
        var watch = Stopwatch.StartNew();
        log($"Copy: {from.Label}  →  {to.Label}");
        await from.EnsureSourceReadyAsync();
        await to.EnsureSchemaAsync(log);

        var data = await LoadAllAsync(from);
        await using var target = to.NewContext();
        var tables = Tables(target);

        // 1) The target must hold no business data, unless --replace
        var busy = new List<string>();
        foreach (var type in tables)
        {
            var count = await CountAsync(target, type.ClrType);
            if (count > 0 && !SetupTables.Contains(type.GetTableName())) busy.Add($"{type.GetTableName()} ({count})");
        }
        if (busy.Count > 0 && !replace)
            throw new TargetNotEmptyException(
                $"{to.Label} already has data: {string.Join(", ", busy)}. Nothing was changed. " +
                "Run again with --replace to delete it and copy over it.");

        // 2) Empty the target, children first, in batches
        foreach (var type in tables.Reverse())
        {
            var deleted = 0;
            while (true)
            {
                var batch = await DeleteBatchAsync(to, type.ClrType);
                if (batch == 0) break;
                deleted += batch;
            }
            if (deleted > 0) log($"  emptied {type.GetTableName(),-20} {deleted,8} rows");
        }

        // 3) Copy, parents first, in batches, keeping the ids
        foreach (var type in tables)
        {
            var rows = data[type.ClrType];
            for (var i = 0; i < rows.Count; i += BatchSize)
            {
                await using var db = to.NewContext();
                db.ChangeTracker.AutoDetectChangesEnabled = false;
                db.AddRange(rows.Skip(i).Take(BatchSize));
                await db.SaveChangesAsync();
            }
            log($"  copied  {type.GetTableName(),-20} {rows.Count,8} rows");
        }

        // 4) New rows must get the next id after the copied ones
        if (to.IsDsql) await RestartNumberingAsync(to, tables);
        await ProbeNumberingAsync(to);

        // 5) Fresh statistics, so DSQL uses the indexes at once (P4)
        if (to.IsDsql)
        {
            await using var db = to.NewContext();
            foreach (var type in tables)
                await db.Database.ExecuteSqlRawAsync($"ANALYZE \"{type.GetTableName()}\"");
        }

        log($"Copy done in {watch.Elapsed.TotalSeconds:0.0} s.");
    }

    /// <summary>Every moved table of one database, read inside one REPEATABLE READ snapshot.</summary>
    internal static async Task<Dictionary<Type, List<object>>> LoadAllAsync(Database database)
    {
        await using var db = database.NewContext();
        await using var snapshot = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        var result = new Dictionary<Type, List<object>>();
        foreach (var type in Tables(db))
            result[type.ClrType] = await Call<Task<List<object>>>(nameof(LoadTyped), type.ClrType, db);
        await snapshot.RollbackAsync(); // read only
        return result;
    }

    private static async Task<List<object>> LoadTyped<T>(AppDbContext db) where T : class =>
        (await db.Set<T>().AsNoTracking().ToListAsync()).Cast<object>().ToList();

    private static Task<int> CountAsync(AppDbContext db, Type type) => Call<Task<int>>(nameof(CountTyped), type, db);

    private static Task<int> CountTyped<T>(AppDbContext db) where T : class => db.Set<T>().CountAsync();

    private static async Task<int> DeleteBatchAsync(Database database, Type type)
    {
        await using var db = database.NewContext();
        return await Call<Task<int>>(nameof(DeleteBatchTyped), type, db);
    }

    private static async Task<int> DeleteBatchTyped<T>(AppDbContext db) where T : class
    {
        var rows = await db.Set<T>().AsNoTracking().Take(BatchSize).ToListAsync();
        if (rows.Count == 0) return 0;
        db.RemoveRange(rows);
        await db.SaveChangesAsync();
        return rows.Count;
    }

    private static TResult Call<TResult>(string method, Type type, AppDbContext db) =>
        (TResult)typeof(DataMover).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(type).Invoke(null, [db])!;

    /// <summary>
    /// PostgreSQL / DSQL: rows inserted with their own ids do not move the auto-numbering on, so it is restarted after the
    /// highest id. (MySQL moves its AUTO_INCREMENT on by itself.)
    /// </summary>
    private async Task RestartNumberingAsync(Database database, IReadOnlyList<IEntityType> tables)
    {
        await using var db = database.NewContext();
        foreach (var type in tables)
        {
            var key = type.FindPrimaryKey()!.Properties;
            if (key.Count != 1 || key[0].ValueGenerated != ValueGenerated.OnAdd) continue;
            if (key[0].ClrType != typeof(int) && key[0].ClrType != typeof(long)) continue;

            var table = type.GetTableName()!;
            var column = key[0].GetColumnName();
            // ToListAsync, not SingleAsync: the SQL is sent as written (no wrapping sub-query)
            var max = (await db.Database
                .SqlQueryRaw<long>($"SELECT COALESCE(MAX(\"{column}\"), 0)::bigint AS \"Value\" FROM \"{table}\"")
                .ToListAsync()).Single();
            try
            {
                await db.Database.SqlQueryRaw<long>(
                        $"SELECT setval(pg_get_serial_sequence('\"{table}\"', '{column}'), {max + 1}, false) AS \"Value\"")
                    .ToListAsync();
            }
            catch (Npgsql.PostgresException)
            {
                // fallback: the identity column's own restart
                await db.Database.ExecuteSqlRawAsync($"ALTER TABLE \"{table}\" ALTER COLUMN \"{column}\" RESTART WITH {max + 1}");
            }
            log($"  numbering of {table} continues at {max + 1}");
        }
    }

    /// <summary>Adds and removes one test row in the main tables, to prove that new rows get new ids (no clash with copied ones).</summary>
    private async Task ProbeNumberingAsync(Database database)
    {
        var tag = "__probe_" + Guid.NewGuid().ToString("N")[..12];
        await using var db = database.NewContext();
        var driver = await db.Drivers.AsNoTracking().OrderBy(d => d.Id).FirstOrDefaultAsync();
        var area = await db.Areas.AsNoTracking().OrderBy(a => a.Id).FirstOrDefaultAsync();

        async Task Probe<T>(string table, IQueryable<T> set, Func<T, long> id, T row) where T : class
        {
            var before = await set.Select(x => x).AsNoTracking().ToListAsync();
            var max = before.Count == 0 ? 0 : before.Max(id);
            db.Add(row);
            await db.SaveChangesAsync();
            var got = id(row);
            db.Remove(row);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            if (got <= max) throw new InvalidOperationException($"{table}: a new row got id {got}, but copied ids go up to {max}.");
        }

        await Probe("Areas", db.Areas, a => a.Id, new Area { Name = tag, IsActive = false });
        await Probe("Drivers", db.Drivers, d => d.Id, new Driver { Name = tag, Phone = tag, IsActive = false, CreatedAt = DateTime.UtcNow });
        await Probe("ImportAliases", db.ImportAliases, a => a.Id, new ImportAlias { Kind = "Probe", Text = tag });
        await Probe("AuditLog", db.AuditLog, a => a.Id,
            new AuditEntry { At = DateTime.UtcNow, UserName = "data-move", Action = "Probe", Entity = "Probe", EntityId = tag });
        if (driver is not null && area is not null)
        {
            await Probe("Orders", db.Orders, o => o.Id, new Order
            {
                OrderDate = new DateTime(1900, 1, 1), CustomerPhone = tag[..20], AreaId = area.Id, DriverId = driver.Id,
                CreatedAt = DateTime.UtcNow,
            });
            await Probe("Settlements", db.Settlements, s => s.Id, new Settlement
            {
                DriverId = driver.Id, Day = new DateTime(1900, 1, 1), SettledAt = DateTime.UtcNow, SettledBy = "data-move",
            });
        }
        log("  new rows get new ids: checked");
    }

    // ------------------------------------------------------------------ check

    /// <summary>Compares every row of every moved table, and the money totals. Returns true when both sides are identical.</summary>
    public async Task<bool> CheckAsync(Database from, Database to, string? reportPath)
    {
        log($"Check: {from.Label}  ⇔  {to.Label}");
        var left = await LoadAllAsync(from);
        var right = await LoadAllAsync(to);
        await using var db = from.NewContext();

        var report = new StringBuilder();
        report.AppendLine($"## Data check · {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC");
        report.AppendLine();
        report.AppendLine($"* Source: {from.Label}");
        report.AppendLine($"* Target: {to.Label}");
        report.AppendLine();
        report.AppendLine("| Table | Source rows | Target rows | Missing | Extra | Different | Fingerprint | Result |");
        report.AppendLine("| --- | ---: | ---: | ---: | ---: | ---: | --- | --- |");

        var ok = true;
        var details = new StringBuilder();
        foreach (var type in Tables(db))
        {
            var a = Rows(type, left[type.ClrType]);
            var b = Rows(type, right[type.ClrType]);
            var missing = a.Keys.Where(k => !b.ContainsKey(k)).ToList();
            var extra = b.Keys.Where(k => !a.ContainsKey(k)).ToList();
            var different = a.Keys.Where(k => b.TryGetValue(k, out var row) && row != a[k]).ToList();
            var same = missing.Count == 0 && extra.Count == 0 && different.Count == 0;
            ok &= same;
            var fingerprint = Fingerprint(a.Values);
            report.AppendLine(
                $"| {type.GetTableName()} | {a.Count} | {b.Count} | {missing.Count} | {extra.Count} | {different.Count} | " +
                $"`{fingerprint}`{(Fingerprint(b.Values) == fingerprint ? "" : " ≠ `" + Fingerprint(b.Values) + "`")} | {(same ? "✅" : "❌")} |");

            if (!same)
            {
                details.AppendLine($"* {type.GetTableName()}:" +
                    (missing.Count > 0 ? $" missing ids {string.Join(", ", missing.Take(5))};" : "") +
                    (extra.Count > 0 ? $" extra ids {string.Join(", ", extra.Take(5))};" : "") +
                    string.Concat(different.Take(5).Select(k => $" id {k} differs in {string.Join("/", DifferentColumns(type, a[k], b[k]))};")));
            }
        }

        var money = MoneyReport(left, right, out var moneyOk);
        ok &= moneyOk;
        report.AppendLine();
        report.Append(money);
        if (details.Length > 0)
        {
            report.AppendLine();
            report.AppendLine("### Differences (ids and column names only)");
            report.Append(details);
        }
        report.AppendLine();
        report.AppendLine(ok ? "**Result: identical (100 %).**" : "**Result: NOT identical. Do not switch over.**");

        log(report.ToString());
        if (reportPath is not null) await File.WriteAllTextAsync(reportPath, report.ToString());
        return ok;
    }

    private static string MoneyReport(Dictionary<Type, List<object>> left, Dictionary<Type, List<object>> right, out bool ok)
    {
        var sb = new StringBuilder();
        var a = left[typeof(Order)].Cast<Order>().ToList();
        var b = right[typeof(Order)].Cast<Order>().ToList();

        sb.AppendLine("| Orders | Source count | Target count | Source Σ amount | Target Σ amount | Source Σ commission | Target Σ commission |");
        sb.AppendLine("| --- | ---: | ---: | ---: | ---: | ---: | ---: |");
        ok = true;
        foreach (var status in Enum.GetValues<OrderStatus>())
        {
            var sa = a.Where(o => o.Status == status).ToList();
            var sbb = b.Where(o => o.Status == status).ToList();
            ok &= sa.Count == sbb.Count && sa.Sum(o => o.Amount) == sbb.Sum(o => o.Amount) && sa.Sum(o => o.Commission) == sbb.Sum(o => o.Commission);
            sb.AppendLine($"| {status} | {sa.Count} | {sbb.Count} | {M(sa.Sum(o => o.Amount))} | {M(sbb.Sum(o => o.Amount))} | " +
                          $"{M(sa.Sum(o => o.Commission))} | {M(sbb.Sum(o => o.Commission))} |");
        }

        // per day and driver: count of each status, Σ amount, Σ commission of delivered orders
        static Dictionary<(DateTime, int), string> Groups(IEnumerable<Order> orders) => orders
            .GroupBy(o => (o.OrderDate.Date, o.DriverId))
            .ToDictionary(g => g.Key, g => string.Join(";",
                g.Count(o => o.Status == OrderStatus.Assigned), g.Count(o => o.Status == OrderStatus.Delivered),
                g.Count(o => o.Status == OrderStatus.Returned), M(g.Sum(o => o.Amount)),
                M(g.Where(o => o.Status == OrderStatus.Delivered).Sum(o => o.Commission))));
        var ga = Groups(a);
        var gb = Groups(b);
        var badGroups = ga.Count(kv => !gb.TryGetValue(kv.Key, out var v) || v != kv.Value) + gb.Keys.Count(k => !ga.ContainsKey(k));
        ok &= badGroups == 0;
        sb.AppendLine();
        sb.AppendLine($"* Day × driver groups: {ga.Count} in the source, {gb.Count} in the target, {badGroups} different.");

        var la = left[typeof(Settlement)].Cast<Settlement>().ToList();
        var lb = right[typeof(Settlement)].Cast<Settlement>().ToList();
        (string Name, Func<Settlement, decimal> Get)[] columns =
        [
            ("collected", s => s.CollectedAmount), ("commission", s => s.Commission), ("previous balance", s => s.PreviousBalance),
            ("due", s => s.AmountDue), ("received", s => s.AmountReceived), ("balance", s => s.Balance),
        ];
        var settlementsOk = columns.All(c => la.Sum(c.Get) == lb.Sum(c.Get));
        ok &= settlementsOk;
        sb.AppendLine($"* Settlements ({la.Count} / {lb.Count}): " +
                      string.Join(" · ", columns.Select(c => $"Σ {c.Name} {M(la.Sum(c.Get))} / {M(lb.Sum(c.Get))}")) +
                      (settlementsOk ? " ✅" : " ❌"));
        return sb.ToString();

        static string M(decimal value) => value.ToString("#,0.00", CultureInfo.InvariantCulture);
    }

    /// <summary>id → one text line holding every column, in a form that is the same on MySQL and PostgreSQL.</summary>
    internal static Dictionary<string, string> Rows(IEntityType type, IEnumerable<object> rows)
    {
        var key = type.FindPrimaryKey()!.Properties;
        var columns = Columns(type);
        return rows.ToDictionary(
            r => string.Join("|", key.Select(p => Format(Value(p, r)))),
            r => string.Join("\u001f", columns.Select(p => Format(Value(p, r)))),
            StringComparer.Ordinal);
    }

    private static IEnumerable<string> DifferentColumns(IEntityType type, string a, string b)
    {
        var columns = Columns(type);
        var va = a.Split('\u001f');
        var vb = b.Split('\u001f');
        for (var i = 0; i < columns.Count; i++)
            if (i >= va.Length || i >= vb.Length || va[i] != vb[i]) yield return columns[i].Name;
    }

    private static List<IProperty> Columns(IEntityType type) =>
        type.GetProperties().OrderBy(p => p.Name, StringComparer.Ordinal).ToList();

    private static object? Value(IProperty property, object row) =>
        property.PropertyInfo is { } info ? info.GetValue(row)
        : property.FieldInfo is { } field ? field.GetValue(row)
        : throw new InvalidOperationException($"{property.DeclaringType.DisplayName()}.{property.Name} has no CLR member to compare.");

    internal static string Format(object? value) => value switch
    {
        null => "∅",
        DateTime d => d.Ticks.ToString(CultureInfo.InvariantCulture),
        DateTimeOffset o => o.UtcTicks.ToString(CultureInfo.InvariantCulture),
        decimal m => m.ToString("0.##########", CultureInfo.InvariantCulture),
        double x => x.ToString("R", CultureInfo.InvariantCulture),
        float f => f.ToString("R", CultureInfo.InvariantCulture),
        bool b => b ? "1" : "0",
        Enum e => Convert.ToInt64(e, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };

    private static string Fingerprint(IEnumerable<string> rows)
    {
        var text = string.Join("\n", rows.Order(StringComparer.Ordinal));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..12].ToLowerInvariant();
    }
}
