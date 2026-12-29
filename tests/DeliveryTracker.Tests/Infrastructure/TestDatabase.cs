using DeliveryTracker.Core.Data;
using DeliveryTracker.Core.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using MySql.Data.MySqlClient;

namespace DeliveryTracker.Tests.Infrastructure;

/// <summary>
/// A real MySQL database used only by tests. It is dropped and re-created from the app's
/// migrations once per test run, and emptied before every test.
/// Safety: the database name must contain "test", so the real database can never be wiped by mistake.
/// </summary>
public sealed class TestDatabase : IAsyncLifetime
{
    public const string EnvVar = "DT_TEST_CONNECTION";

    private DbContextOptions<AppDbContext>? _options;

    /// <summary>For the API tests, which start the real API against this database.</summary>
    public string? ConnectionString { get; private set; }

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

        var database = new MySqlConnectionStringBuilder(connectionString).Database;
        if (string.IsNullOrWhiteSpace(database) || !database.Contains("test", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                "Refusing to run: the test database name must contain 'test' (tests delete all data in it).");

        ConnectionString = connectionString;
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
        await db.Users.ExecuteDeleteAsync(); // their roles and claims go with them (cascade)

        db.Settings.AddRange(
            new AppSetting { Key = SettingKeys.CompanyName, Value = "شركة التوصيل" },
            new AppSetting { Key = SettingKeys.CurrencyCode, Value = "USD" },
            new AppSetting { Key = SettingKeys.CurrencySymbol, Value = "$" },
            new AppSetting { Key = SettingKeys.DefaultDeliveryFee, Value = "1.5" });
        await db.SaveChangesAsync();
    }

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
