using Amazon;
using Amazon.DSQL.Util;
using DeliveryTracker.Core.Data;
using DeliveryTracker.Core.Services;
using Npgsql;

// Usage: DeliveryTracker.DbSetup --endpoint <cluster>.dsql.<region>.on.aws --region eu-central-1 --app-role-arn <Lambda role ARN>
var options = ParseArgs(args);
var endpoint = Required(options, "endpoint");
var region = RegionEndpoint.GetBySystemName(options.GetValueOrDefault("region") ?? "eu-central-1");
var appRoleArn = Required(options, "app-role-arn");
const string appRole = "app";

var connectionString = new NpgsqlConnectionStringBuilder
{
    Host = endpoint,
    Port = 5432,
    Database = "postgres",
    Username = "admin",
    Password = DSQLAuthTokenGenerator.GenerateDbConnectAdminAuthToken(region, endpoint),
    SslMode = SslMode.VerifyFull,
    NoResetOnClose = true,
    Pooling = false,
}.ConnectionString;

await using var connection = new NpgsqlConnection(connectionString);
await connection.OpenAsync();
Console.WriteLine($"Connected to {endpoint} ({connection.PostgreSqlVersion})");

// 1) Tables (only when the database is empty)
if (await DsqlSchema.ExistsAsync(connection))
{
    Console.WriteLine("Schema exists: nothing to create.");
}
else
{
    Console.WriteLine("Empty database: creating the schema...");
    await DsqlSchema.CreateAsync(connection, DsqlSchema.CreateScript(), Console.WriteLine);
}

// 2) The "app" role for the Lambda: read and write rows only (no DDL), signed in through the Lambda's IAM role
if (!await ScalarBoolAsync($"SELECT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '{appRole}')"))
{
    await ExecAsync($"CREATE ROLE {appRole} WITH LOGIN");
    Console.WriteLine($"Created role {appRole}");
}

var mapped = await ScalarBoolAsync(
    "SELECT EXISTS (SELECT 1 FROM sys.iam_pg_role_mappings WHERE pg_role_name = @role AND arn = @arn)",
    ("role", appRole), ("arn", appRoleArn));
if (!mapped)
{
    await ExecAsync($"AWS IAM GRANT {appRole} TO '{appRoleArn.Replace("'", "''")}'");
    Console.WriteLine($"Mapped {appRoleArn} to {appRole}");
}

// (No GRANT USAGE ON SCHEMA public: DSQL treats "public" as a system entity, and every role may already use it.)
await ExecAsync($"GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO {appRole}");
Console.WriteLine($"Granted table access to {appRole}");

// 3) The two roles of the app (also created by the API at start; here so the first sign-in works at once)
foreach (var role in AppRoles.All)
{
    var exists = await ScalarBoolAsync("SELECT EXISTS (SELECT 1 FROM \"AspNetRoles\" WHERE \"NormalizedName\" = @n)", ("n", role.ToUpperInvariant()));
    if (exists) continue;
    await using var insert = new NpgsqlCommand(
        "INSERT INTO \"AspNetRoles\" (\"Id\", \"Name\", \"NormalizedName\", \"ConcurrencyStamp\") VALUES (@id, @name, @norm, @stamp)", connection);
    insert.Parameters.AddWithValue("id", Guid.NewGuid().ToString());
    insert.Parameters.AddWithValue("name", role);
    insert.Parameters.AddWithValue("norm", role.ToUpperInvariant());
    insert.Parameters.AddWithValue("stamp", Guid.NewGuid().ToString());
    await insert.ExecuteNonQueryAsync();
    Console.WriteLine($"Added role {role}");
}

// 4) Fresh planner statistics (P4: without them DSQL may read whole tables instead of using the indexes)
foreach (var table in new[] { "Orders", "Settlements", "Drivers", "Areas", "AuditLog", "ImportAliases" })
{
    await using var analyze = new NpgsqlCommand($"ANALYZE \"{table}\"", connection) { CommandTimeout = 600 };
    await analyze.ExecuteNonQueryAsync();
}
Console.WriteLine("Statistics refreshed (ANALYZE).");

Console.WriteLine("Database setup done.");
return 0;

async Task ExecAsync(string sql)
{
    await using var command = new NpgsqlCommand(sql, connection);
    await command.ExecuteNonQueryAsync();
}

async Task<bool> ScalarBoolAsync(string sql, params (string Name, object Value)[] parameters)
{
    await using var command = new NpgsqlCommand(sql, connection);
    foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
    return (bool)(await command.ExecuteScalarAsync())!;
}

static Dictionary<string, string> ParseArgs(string[] args)
{
    var result = new Dictionary<string, string>();
    for (var i = 0; i + 1 < args.Length; i += 2)
        if (args[i].StartsWith("--", StringComparison.Ordinal)) result[args[i][2..]] = args[i + 1];
    return result;
}

static string Required(Dictionary<string, string> options, string name) =>
    options.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value)
        ? value
        : throw new ArgumentException($"--{name} is required");
