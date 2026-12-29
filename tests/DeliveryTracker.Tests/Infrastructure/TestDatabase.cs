using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using DeliveryTracker.Core.Data;
using DeliveryTracker.Core.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using MySql.Data.MySqlClient;
using Npgsql;

namespace DeliveryTracker.Tests.Infrastructure;

/// <summary>
/// A real database used only by tests, emptied before every test.
///
/// * MySQL (default): dropped and re-created from the app's migrations once per run.
///   Safety: the database name must contain "test", so the real database can never be wiped by mistake.
/// * PostgreSQL / Aurora DSQL (DT_TEST_PROVIDER=postgres): the schema is created from the EF model, one statement per
///   transaction (a DSQL rule). Use only an empty, dedicated test database or cluster: set DT_TEST_DEDICATED=1.
///   A report of the schema steps is written to dsql-schema-report.txt in the test output folder.
/// </summary>
public sealed class TestDatabase : IAsyncLifetime
{
    public const string EnvVar = "DT_TEST_CONNECTION";
    public const string ProviderVar = "DT_TEST_PROVIDER";

    private DbContextOptions<AppDbContext>? _options;

    /// <summary>For the API tests, which start the real API against this database (MySQL only).</summary>
    public string? ConnectionString { get; private set; }

    public bool IsPostgres { get; private set; }

    /// <summary>Set when no test database is configured: database tests are then skipped.</summary>
    public string? SkipReason { get; private set; }

    public async ValueTask InitializeAsync()
    {
        var connectionString = ReadConnectionString();
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            SkipReason = $"No test database configured. Set {EnvVar} or create testsettings.local.json (see tests/README.md).";
            return;
        }

        ConnectionString = connectionString;
        IsPostgres = string.Equals(Environment.GetEnvironmentVariable(ProviderVar), "postgres", StringComparison.OrdinalIgnoreCase);

        if (IsPostgres)
        {
            if (Environment.GetEnvironmentVariable("DT_TEST_DEDICATED") != "1")
                throw new InvalidOperationException("Refusing to run: PostgreSQL tests need an empty dedicated test database (set DT_TEST_DEDICATED=1).");
            _options = new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql(connectionString)
                .AddInterceptors(new DsqlTransactionInterceptor())
                .Options;
            await CreatePostgresSchemaAsync();
            return;
        }

        var database = new MySqlConnectionStringBuilder(connectionString).Database;
        if (string.IsNullOrWhiteSpace(database) || !database.Contains("test", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                "Refusing to run: the test database name must contain 'test' (tests delete all data in it).");

        _options = new DbContextOptionsBuilder<AppDbContext>().UseMySQL(connectionString).Options;

        await using var db = new AppDbContext(_options);
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync(); // also proves that all migrations apply on an empty database
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    public void SkipIfUnavailable()
    {
        if (SkipReason is not null) Assert.Skip(SkipReason);
    }

    /// <summary>API tests start the real API, which uses MySQL today.</summary>
    public void SkipIfNotMySql()
    {
        SkipIfUnavailable();
        if (IsPostgres) Assert.Skip("The API still uses MySQL; API tests run in the MySQL CI.");
    }

    public IDbContextFactory<AppDbContext> Factory =>
        new OptionsFactory(_options ?? throw new InvalidOperationException(SkipReason ?? "Test database not ready."));

    /// <summary>Empties the business tables and restores the default settings.</summary>
    public async Task ResetAsync()
    {
        SkipIfUnavailable();
        await using var db = Factory.CreateDbContext();
        await db.AuditLog.ExecuteDeleteAsync();
        await db.IdempotencyRecords.ExecuteDeleteAsync();
        await db.Orders.ExecuteDeleteAsync();
        await db.Settlements.ExecuteDeleteAsync();
        await db.ImportAliases.ExecuteDeleteAsync();
        await db.Drivers.ExecuteDeleteAsync();
        await db.Areas.ExecuteDeleteAsync();
        await db.Settings.ExecuteDeleteAsync();
        await db.UserRoles.ExecuteDeleteAsync();
        await db.Users.ExecuteDeleteAsync();

        db.Settings.AddRange(
            new AppSetting { Key = SettingKeys.CompanyName, Value = "شركة التوصيل" },
            new AppSetting { Key = SettingKeys.CurrencyCode, Value = "USD" },
            new AppSetting { Key = SettingKeys.CurrencySymbol, Value = "$" },
            new AppSetting { Key = SettingKeys.DefaultDeliveryFee, Value = "1.5" });
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Creates the schema statement by statement, each in its own transaction (Aurora DSQL allows one DDL per transaction).
    /// If DSQL refuses a plain CREATE INDEX, it retries as CREATE INDEX ASYNC and waits for the job.
    /// </summary>
    private async Task CreatePostgresSchemaAsync()
    {
        var report = new StringBuilder();
        await using var db = new AppDbContext(_options!);
        var script = DsqlSql.Adapt(db.Database.GenerateCreateScript());
        var statements = Regex.Split(script, @";\s*\n")
            .Select(s => s.Trim())
            .Where(s => s.Length > 0 && !s.StartsWith("--", StringComparison.Ordinal))
            .ToList();

        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        report.AppendLine($"Server: {connection.PostgreSqlVersion} · {statements.Count} statements");

        foreach (var sql in statements)
        {
            var first = sql.Split('\n')[0];
            var watch = Stopwatch.StartNew();
            try
            {
                await using var command = new NpgsqlCommand(sql, connection);
                await command.ExecuteNonQueryAsync();
                report.AppendLine($"OK    {watch.ElapsedMilliseconds,6} ms  {first}");
            }
            catch (PostgresException ex) when (Regex.IsMatch(sql, @"^CREATE (UNIQUE )?INDEX ") && ex.MessageText.Contains("ASYNC", StringComparison.OrdinalIgnoreCase))
            {
                var asyncSql = Regex.Replace(sql, @"^CREATE (UNIQUE )?INDEX ", m => m.Value + "ASYNC ");
                await using var command = new NpgsqlCommand(asyncSql, connection);
                var jobId = await command.ExecuteScalarAsync();
                await using var wait = new NpgsqlCommand($"CALL sys.wait_for_job('{jobId}')", connection);
                await wait.ExecuteNonQueryAsync();
                report.AppendLine($"ASYNC {watch.ElapsedMilliseconds,6} ms  {first}   (plain CREATE INDEX refused: {ex.MessageText})");
            }
            catch (PostgresException ex)
            {
                report.AppendLine($"FAIL  {watch.ElapsedMilliseconds,6} ms  {first}\n      {ex.SqlState}: {ex.MessageText}");
                await File.WriteAllTextAsync(ReportPath, report.ToString());
                throw new InvalidOperationException($"Schema statement failed ({ex.SqlState}: {ex.MessageText}): {first}", ex);
            }
        }

        await File.WriteAllTextAsync(ReportPath, report.ToString());
    }

    private static string ReportPath => Path.Combine(AppContext.BaseDirectory, "dsql-schema-report.txt");

    private static string? ReadConnectionString()
    {
        var fromEnv = Environment.GetEnvironmentVariable(EnvVar);
        if (!string.IsNullOrWhiteSpace(fromEnv)) return fromEnv;

        var config = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("testsettings.local.json", optional: true)
            .Build();
        return config["ConnectionString"];
    }

    private sealed class OptionsFactory(DbContextOptions<AppDbContext> options) : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);
    }
}

[CollectionDefinition(Name)]
public sealed class DatabaseCollection : ICollectionFixture<TestDatabase>
{
    public const string Name = "database";
}
