namespace DeliveryTracker.DataMove;

// DeliveryTracker.DataMove: see docs/modernization/DATA_MIGRATION.md
//   copy  --from <db> --to <db> [--replace] [--report file.md]   copy everything, then check it (exit 2 if not identical)
//   check --from <db> --to <db> [--report file.md]               compare only
//   seed  --to mysql:env:NAME [--days 90] [--seed 1]             made-up data, test/rehearsal databases only
// <db> is mysql:env:NAME (connection string in environment variable NAME) or dsql:ENDPOINT. Add --region for DSQL.
// Exit codes: 0 done and identical · 1 error · 2 copy not identical · 3 refused: target already has data

// A named class instead of top-level statements: the test project also hosts the API's Program class.
internal static class Cli
{
    public static async Task<int> Main(string[] args)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help")
        {
            Console.WriteLine("Usage: copy|check --from <db> --to <db> [--replace] [--report file.md]   |   seed --to mysql:env:NAME [--days 90]");
            return 1;
        }

        var command = args[0];
        var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var flags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 1; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal)) continue;
            var name = args[i][2..];
            if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal)) options[name] = args[++i];
            else flags.Add(name);
        }

        string Need(string name) => options.TryGetValue(name, out var v) ? v : throw new ArgumentException($"--{name} is required");
        var region = options.GetValueOrDefault("region") ?? Environment.GetEnvironmentVariable("AWS_REGION") ?? "eu-central-1";
        void Log(string line) => Console.WriteLine(line);

        try
        {
            switch (command)
            {
                case "seed":
                {
                    await using var target = Database.Parse(Need("to"), region);
                    await new Seeder(Log).SeedAsync(target, int.Parse(options.GetValueOrDefault("days") ?? "90"), int.Parse(options.GetValueOrDefault("seed") ?? "1"));
                    return 0;
                }
                case "copy":
                case "check":
                {
                    await using var from = Database.Parse(Need("from"), region);
                    await using var to = Database.Parse(Need("to"), region);
                    var mover = new DataMover(Log);
                    if (command == "copy") await mover.CopyAsync(from, to, flags.Contains("replace"));
                    return await mover.CheckAsync(from, to, options.GetValueOrDefault("report")) ? 0 : 2;
                }
                default:
                    Console.Error.WriteLine($"Unknown command '{command}'.");
                    return 1;
            }
        }
        catch (TargetNotEmptyException ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 3;
        }
        catch (Exception ex)
        {
            // the message only: connection strings are never printed
            Console.Error.WriteLine($"Failed: {ex.GetType().Name}: {ex.Message}");
            if (ex.InnerException is not null) Console.Error.WriteLine($"  {ex.InnerException.GetType().Name}: {ex.InnerException.Message}");
            return 1;
        }
    }
}
