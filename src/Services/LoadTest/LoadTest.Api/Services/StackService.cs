namespace LoadTest.Api.Services;

/// <summary>An API or database server that load-test mode changes. This list is the only thing LoadTest can touch.</summary>
public sealed record StackService(string Name, string DisplayName, string Stack, string Variable, bool IsDatabase = false)
{
    public string ContainerName => $"supadupa-{Stack}-{Name}-1";

    /// <summary>Where the service listens, for the load generator (a container in the same Docker network).</summary>
    public string InternalUrl => $"http://{Name}:8080";

    public static readonly IReadOnlyList<string> Stacks = ["manufacturer", "agency"];

    public static readonly IReadOnlyList<StackService> All =
    [
        new("identity", "Identity", "manufacturer", "IDENTITY"),
        new("manufacturer", "Manufacturer", "manufacturer", "MANUFACTURER"),
        new("sql-manufacturer", "Manufacturer database", "manufacturer", "SQL", IsDatabase: true),
        new("agency", "Agency", "agency", "AGENCY"),
        new("sync", "Sync", "agency", "SYNC"),
        new("sales", "Sales", "agency", "SALES"),
        new("payment", "Payment", "agency", "PAYMENT"),
        new("sql-agency", "Agency database", "agency", "SQL", IsDatabase: true)
    ];

    public static readonly IReadOnlyList<StackService> Apis = All.Where(s => !s.IsDatabase).ToList();

    /// <summary>The APIs a load test sends requests to.</summary>
    public static readonly IReadOnlyList<StackService> UnderTest = All.Where(s => s.Name is "identity" or "manufacturer" or "agency").ToList();
}
