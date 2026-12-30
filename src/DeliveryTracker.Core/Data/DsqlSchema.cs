using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DeliveryTracker.Core.Data;

/// <summary>
/// Creates the database schema on Aurora DSQL (or PostgreSQL) from the EF model, following DSQL's rules
/// (found in the P3 spike): one statement per transaction, indexes built with CREATE INDEX ASYNC.
/// Used by the deploy step (tools/DeliveryTracker.DbSetup) and by the DSQL test runs.
/// </summary>
public static partial class DsqlSchema
{
    /// <summary>The CREATE script for the current model, already adapted to DSQL.</summary>
    public static string CreateScript()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql("Host=unused").Options;
        using var db = new AppDbContext(options);
        return DsqlSql.Adapt(db.Database.GenerateCreateScript());
    }

    public static IReadOnlyList<string> Statements(string script) =>
        StatementSplitter().Split(script)
            .Select(s => s.Trim())
            .Where(s => s.Length > 0 && !s.StartsWith("--", StringComparison.Ordinal))
            .ToList();

    /// <summary>True when the app's tables already exist.</summary>
    public static async Task<bool> ExistsAsync(NpgsqlConnection connection)
    {
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM information_schema.tables WHERE table_schema = 'public' AND table_name = 'Orders'", connection);
        return Convert.ToInt64(await command.ExecuteScalarAsync()) > 0;
    }

    /// <summary>Runs each statement in its own transaction. Indexes use CREATE INDEX ASYNC and are waited for.</summary>
    public static async Task CreateAsync(NpgsqlConnection connection, string script, Action<string> log)
    {
        var statements = Statements(script);
        log($"Server: {connection.PostgreSqlVersion} · {statements.Count} statements");
        foreach (var sql in statements)
        {
            var first = sql.Split('\n')[0];
            var watch = Stopwatch.StartNew();
            try
            {
                if (IndexStatement().IsMatch(sql))
                {
                    var asyncSql = IndexStatement().Replace(sql, m => m.Value + "ASYNC ", 1);
                    await using var command = new NpgsqlCommand(asyncSql, connection);
                    var jobId = await command.ExecuteScalarAsync();
                    // building an index can take minutes (P3: up to 30 s on an empty table)
                    await using var wait = new NpgsqlCommand("CALL sys.wait_for_job(@job)", connection) { CommandTimeout = 600 };
                    wait.Parameters.AddWithValue("job", jobId?.ToString() ?? string.Empty);
                    await wait.ExecuteNonQueryAsync();
                    log($"ASYNC {watch.ElapsedMilliseconds,6} ms  {first}");
                }
                else
                {
                    await using var command = new NpgsqlCommand(sql, connection);
                    await command.ExecuteNonQueryAsync();
                    log($"OK    {watch.ElapsedMilliseconds,6} ms  {first}");
                }
            }
            catch (PostgresException ex)
            {
                log($"FAIL  {watch.ElapsedMilliseconds,6} ms  {first}\n      {ex.SqlState}: {ex.MessageText}");
                throw new InvalidOperationException($"Schema statement failed ({ex.SqlState}: {ex.MessageText}): {first}", ex);
            }
        }
    }

    [GeneratedRegex(@";\s*\n")]
    private static partial Regex StatementSplitter();

    [GeneratedRegex(@"^CREATE (UNIQUE )?INDEX ")]
    private static partial Regex IndexStatement();
}
