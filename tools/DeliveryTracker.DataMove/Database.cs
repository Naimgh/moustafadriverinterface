using Amazon;
using Amazon.DSQL.Util;
using DeliveryTracker.Core.Data;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using Npgsql;

namespace DeliveryTracker.DataMove;

/// <summary>
/// One side of a move. Written on the command line as:
/// * <c>mysql:env:NAME</c>: MySQL, connection string read from the environment variable NAME (never typed on the command line);
/// * <c>dsql:ENDPOINT</c>: Aurora DSQL, signed in as "admin" with short-lived IAM tokens from your AWS credentials.
/// </summary>
public sealed class Database : IAsyncDisposable
{
    private readonly NpgsqlDataSource? _dataSource;

    private Database(string label, bool isDsql, DbContextOptions<AppDbContext> options, NpgsqlDataSource? dataSource, string? mySqlName)
    {
        Label = label;
        IsDsql = isDsql;
        Options = options;
        _dataSource = dataSource;
        MySqlName = mySqlName;
    }

    /// <summary>What the report shows: the engine and the host or database name, never a password.</summary>
    public string Label { get; }
    public bool IsDsql { get; }
    public DbContextOptions<AppDbContext> Options { get; }
    public string? MySqlName { get; }

    public AppDbContext NewContext() => new(Options);

    public static Database Parse(string spec, string region = "eu-central-1")
    {
        if (spec.StartsWith("mysql:env:", StringComparison.OrdinalIgnoreCase))
        {
            var name = spec["mysql:env:".Length..];
            var connection = Environment.GetEnvironmentVariable(name);
            if (string.IsNullOrWhiteSpace(connection))
                throw new ArgumentException($"The environment variable {name} is empty (it must hold the MySQL connection string).");
            return MySql(connection);
        }

        if (spec.StartsWith("dsql:", StringComparison.OrdinalIgnoreCase))
            return Dsql(spec["dsql:".Length..], RegionEndpoint.GetBySystemName(region));

        throw new ArgumentException($"Unknown database '{spec}'. Use mysql:env:NAME or dsql:ENDPOINT.");
    }

    public static Database MySql(string connectionString)
    {
        var builder = new MySqlConnectionStringBuilder(connectionString);
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL(connectionString, o => o.CommandTimeout(300))
            .Options;
        return new Database($"MySQL {builder.Server}/{builder.Database}", false, options, null, builder.Database);
    }

    public static Database Dsql(string endpoint, RegionEndpoint region)
    {
        var connection = new NpgsqlConnectionStringBuilder
        {
            Host = endpoint,
            Port = 5432,
            Database = "postgres",
            Username = "admin",
            SslMode = SslMode.VerifyFull,
            NoResetOnClose = true, // DSQL has no DISCARD ALL (P3, F5)
            Timeout = 30,
            CommandTimeout = 300,
        };
        var dataSource = new NpgsqlDataSourceBuilder(connection.ConnectionString)
            .UsePeriodicPasswordProvider(
                (_, _) => ValueTask.FromResult(DSQLAuthTokenGenerator.GenerateDbConnectAdminAuthToken(region, endpoint)),
                TimeSpan.FromMinutes(10), TimeSpan.FromSeconds(5))
            .Build();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(dataSource)
            .AddInterceptors(new DsqlTransactionInterceptor()) // REPEATABLE READ only (P3, F6)
            .Options;
        return new Database($"Aurora DSQL {endpoint}", true, options, dataSource, null);
    }

    /// <summary>Creates the tables when the database is empty (target side only).</summary>
    public async Task EnsureSchemaAsync(Action<string> log)
    {
        if (IsDsql)
        {
            await using var connection = await _dataSource!.OpenConnectionAsync();
            if (await DsqlSchema.ExistsAsync(connection)) return;
            log("  empty DSQL database: creating the tables…");
            await DsqlSchema.CreateAsync(connection, DsqlSchema.CreateScript(), _ => { });
            return;
        }

        await using var db = NewContext();
        var pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
        if (pending.Count == 0) return;
        log($"  applying {pending.Count} migration(s) to {Label}…");
        await db.Database.MigrateAsync();
    }

    /// <summary>The source must already have the app's current tables: it is never changed.</summary>
    public async Task EnsureSourceReadyAsync()
    {
        if (IsDsql)
        {
            await using var connection = await _dataSource!.OpenConnectionAsync();
            if (!await DsqlSchema.ExistsAsync(connection))
                throw new InvalidOperationException($"{Label} has no tables: nothing to copy.");
            return;
        }

        await using var db = NewContext();
        var pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
        if (pending.Count > 0)
            throw new InvalidOperationException(
                $"{Label} is missing {pending.Count} update(s) of the app ({string.Join(", ", pending)}). " +
                "Start the current app once on it (it updates its own tables), then run this again.");
    }

    public ValueTask DisposeAsync() => _dataSource?.DisposeAsync() ?? ValueTask.CompletedTask;
}
