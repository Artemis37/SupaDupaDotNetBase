using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using Database.Seeder;
using Database.Seeder.Generation;
using Database.Seeder.Sql;
using Database.Seeder.Writers;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Shared.Infrastructure.Sharding;

// Fills the dev databases with a large, skewed data set for query performance testing. See README.md.
//   --yes          don't ask before wiping
//   --wipe-only    empty the databases and stop
//   --scale 0.01   shrink every count (Seed:Scale)
//   --seed 7       another random data set (Seed:RandomSeed)
// Any setting can be overridden the same way, e.g. --Seed:Vehicles 2000000

const string Label = "seeder";

bool assumeYes = args.Any(a => a is "--yes" or "-y");
bool wipeOnly = args.Contains("--wipe-only");
var configArgs = args.Where(a => a is not ("--yes" or "-y" or "--wipe-only")).ToArray();

try
{
    var configuration = new ConfigurationBuilder()
        .SetBasePath(AppContext.BaseDirectory)
        .AddJsonFile("appsettings.json", optional: false)
        .AddJsonFile("appsettings.Local.json", optional: true)
        .AddCommandLine(configArgs, new Dictionary<string, string> { ["--scale"] = "Seed:Scale", ["--seed"] = "Seed:RandomSeed" })
        .Build();

    var options = configuration.GetSection(SeedOptions.SectionName).Get<SeedOptions>() ?? new SeedOptions();
    options.Validate();

    var sharding = configuration.GetSection(ShardingOptions.SectionName).Get<ShardingOptions>() ?? new ShardingOptions();
    var shardingErrors = sharding.Validate(new ValidationContext(sharding)).Select(r => r.ErrorMessage).ToList();
    if (shardingErrors.Count > 0) throw new InvalidOperationException(string.Join(" ", shardingErrors));

    var identity = new SeedTarget("identity", RequiredConnectionString(configuration, "Identity"), ["Accounts"]);
    var manufacturer = new SeedTarget("manufacturer", RequiredConnectionString(configuration, "Manufacturer"),
        ["Manufacturers", "VehicleModels", "VehicleVariants", "Vehicles", "BuyRequests", "BuyRequestItems"]);
    var shards = sharding.Shards
        .Select(s => new SeedTarget(s.Name, s.ConnectionString,
            ["Agencies", "VehicleModels", "VehicleVariants", "Vehicles", "Customers", "ImportedVehicles", "VehicleTransactions"]))
        .ToList();
    List<SeedTarget> targets = [identity, manufacturer, .. shards];

    if (!await CheckTargetsAsync(targets, options)) return 1;
    if (!assumeYes && !ConfirmWipe(targets)) return 1;

    var total = Stopwatch.StartNew();
    await Task.WhenAll(targets.Select(DatabaseMaintenance.WipeAsync));

    if (wipeOnly)
    {
        await Task.WhenAll(targets.Select(DatabaseMaintenance.FinishAsync));
        Log.Info(Label, "Databases are empty.");
        return 0;
    }

    Log.Info(Label, $"Planning the data set (scale {options.Scale}, seed {options.RandomSeed})...");
    var data = SeedPlanner.Build(options, new ShardResolver(Options.Create(sharding)));

    await Task.WhenAll(targets.Select(DatabaseMaintenance.DisableNonclusteredIndexesAsync));

    var writer = new BulkWriter(options.BatchSize);
    var writes = new List<Task>
    {
        Task.Run(() => IdentityWriter.WriteAsync(writer, identity, data, options.AccountPassword)),
        Task.Run(() => ManufacturerWriter.WriteAsync(writer, manufacturer, data, options.RandomSeed))
    };
    writes.AddRange(shards.Select((target, index) => Task.Run(() => AgencyShardWriter.WriteAsync(writer, target, data, options, index))));
    await Task.WhenAll(writes);

    Log.Info(Label, "Rebuilding indexes and validating foreign keys...");
    await Task.WhenAll(targets.Select(DatabaseMaintenance.FinishAsync));

    PrintSummary(data, total.Elapsed);
    return 0;
}
catch (Exception ex)
{
    Log.Error(Label, ex is SqlException or InvalidOperationException ? ex.Message : ex.ToString());
    Log.Error(Label, "Seeding failed. Run it again: it wipes the databases first, so a half-finished run is cleaned up.");
    return 1;
}

static string RequiredConnectionString(IConfiguration configuration, string name) =>
    configuration.GetConnectionString(name) is { Length: > 0 } value
        ? value
        : throw new InvalidOperationException($"ConnectionStrings:{name} is missing.");

static async Task<bool> CheckTargetsAsync(List<SeedTarget> targets, SeedOptions options)
{
    bool ok = true;
    foreach (var target in targets)
    {
        if (!target.IsLocalServer && !options.AllowNonLocalServer)
        {
            Log.Error(target.Label, $"'{target.Server}' is not a local server. The seeder wipes databases, so it only runs against " +
                                    "localhost unless Seed:AllowNonLocalServer is true.");
            ok = false;
            continue;
        }

        try
        {
            var missing = await DatabaseMaintenance.FindMissingTablesAsync(target);
            if (missing.Count > 0)
            {
                Log.Error(target.Label, $"{target.Database} is missing tables: {string.Join(", ", missing)}. " +
                                        "Apply the schema with Liquibase first (see src/Database/README.md).");
                ok = false;
                continue;
            }

            if (await DatabaseMaintenance.GetRecoveryModelAsync(target) == "FULL")
            {
                Log.Warn(target.Label, $"{target.Database} uses the FULL recovery model, so the load is fully logged and slower. " +
                                       $"For a dev database: ALTER DATABASE [{target.Database}] SET RECOVERY SIMPLE;");
            }
        }
        catch (SqlException ex)
        {
            Log.Error(target.Label, $"Cannot open {target.Database} on {target.Server}: {ex.Message}");
            ok = false;
        }
    }

    return ok;
}

static bool ConfirmWipe(List<SeedTarget> targets)
{
    Console.WriteLine();
    Console.WriteLine("This DELETES ALL ROWS in these databases (the schema and Liquibase history are kept):");
    foreach (var target in targets) Console.WriteLine($"  {target.Database} on {target.Server}");
    Console.Write("Type 'yes' to continue: ");

    if (string.Equals(Console.ReadLine()?.Trim(), "yes", StringComparison.OrdinalIgnoreCase)) return true;
    Console.WriteLine("Cancelled. Nothing was changed.");
    return false;
}

static void PrintSummary(SeedData data, TimeSpan elapsed)
{
    Console.WriteLine();
    Log.Info(Label, $"Done in {elapsed:hh\\:mm\\:ss}.");
    Console.WriteLine();
    Console.WriteLine("Sign in as any tenant with the password in Seed:AccountPassword (appsettings.json). Largest tenants:");
    Console.WriteLine($"  {data.Manufacturers[0].Username,-20} manufacturer with {data.Manufacturers[0].Weight:P0} of all vehicles");
    foreach (var agency in data.Agencies.Where(a => a.Rank == 0))
    {
        Console.WriteLine($"  {agency.Username,-20} agency with {agency.WeightInShard:P0} of shard {agency.Shard + 1}'s rows");
    }

    var smallest = data.Agencies.Where(a => a.Shard == 0).MaxBy(a => a.Rank)!;
    Console.WriteLine($"  {smallest.Username,-20} one of the smallest agencies (compare its plans with the largest one's)");
}
