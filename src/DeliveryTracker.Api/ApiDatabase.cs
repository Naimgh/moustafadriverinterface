using Amazon;
using Amazon.DSQL.Util;
using DeliveryTracker.Core.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DeliveryTracker.Api;

/// <summary>
/// Chooses the database from configuration:
/// * <c>Database:Provider = MySql</c> (default): <c>ConnectionStrings:Default</c>, as on your computer;
/// * <c>Database:Provider = Dsql</c>: Aurora DSQL at <c>Database:DsqlEndpoint</c>, signed in as <c>Database:DsqlUser</c>
///   (default "app") with short-lived IAM tokens from the Lambda's own AWS role. No password is stored anywhere.
/// </summary>
internal static class ApiDatabase
{
    public static void Add(WebApplicationBuilder builder)
    {
        var config = builder.Configuration;
        var provider = config["Database:Provider"] ?? "MySql";

        if (provider.Equals("Dsql", StringComparison.OrdinalIgnoreCase))
        {
            var endpoint = config["Database:DsqlEndpoint"];
            if (string.IsNullOrWhiteSpace(endpoint))
                throw new InvalidOperationException("Database:DsqlEndpoint is missing.");
            var user = config["Database:DsqlUser"] ?? "app";
            var region = RegionEndpoint.GetBySystemName(config["AWS_REGION"] ?? "eu-central-1");

            var connection = new NpgsqlConnectionStringBuilder
            {
                Host = endpoint,
                Port = 5432,
                Database = "postgres",
                Username = user,
                SslMode = SslMode.VerifyFull,
                NoResetOnClose = true, // DSQL has no DISCARD ALL (P3 spike, F5)
                MaxPoolSize = 10,
                Timeout = 15,
            };

            var dataSource = new NpgsqlDataSourceBuilder(connection.ConnectionString)
                .UsePeriodicPasswordProvider(
                    (_, _) => ValueTask.FromResult(user == "admin"
                        ? DSQLAuthTokenGenerator.GenerateDbConnectAdminAuthToken(region, endpoint)
                        : DSQLAuthTokenGenerator.GenerateDbConnectAuthToken(region, endpoint)),
                    successRefreshInterval: TimeSpan.FromMinutes(10), // tokens last 15 minutes
                    failureRefreshInterval: TimeSpan.FromSeconds(5))
                .Build();

            builder.Services.AddSingleton(dataSource);
            builder.Services.AddDbContextFactory<AppDbContext>(options => options
                .UseNpgsql(dataSource)
                .AddInterceptors(new DsqlTransactionInterceptor())); // REPEATABLE READ only (P3, F6)
            return;
        }

        var connectionString = config.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("ConnectionStrings:Default is missing (appsettings.Development.json or an environment variable).");
        builder.Services.AddDbContextFactory<AppDbContext>(options => options.UseMySQL(connectionString));
    }
}
