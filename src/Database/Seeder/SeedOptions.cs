namespace Database.Seeder;

/// <summary>The "Seed" section of appsettings.json. Counts are the full-scale values; <see cref="Scale"/> multiplies them.</summary>
public sealed class SeedOptions
{
    public const string SectionName = "Seed";

    public double Scale { get; set; } = 1.0;
    public int RandomSeed { get; set; } = 42;
    public string AccountPassword { get; set; } = string.Empty;
    public bool AllowNonLocalServer { get; set; }
    public int BatchSize { get; set; } = 100_000;

    public int Manufacturers { get; set; } = 200;
    public int VehicleModels { get; set; } = 5_000;
    public int VehicleVariants { get; set; } = 50_000;
    public int Vehicles { get; set; } = 10_000_000;
    public int Agencies { get; set; } = 1_000;
    public int CustomersPerShard { get; set; } = 1_000_000;

    public double SoldFraction { get; set; } = 0.5;
    public double SoldOutVariantFraction { get; set; } = 0.3;
    public double ResoldFraction { get; set; } = 0.6;
    public double LargestTenantShare { get; set; } = 0.4;
    public double DeletedFraction { get; set; } = 0.02;
    public int YearsOfHistory { get; set; } = 5;

    public int Scaled(int count, int minimum) => Math.Max(minimum, (int)Math.Round(count * Scale));

    public void Validate()
    {
        if (Scale <= 0) throw new InvalidOperationException("Seed:Scale must be greater than 0.");
        if (BatchSize < 1) throw new InvalidOperationException("Seed:BatchSize must be at least 1.");
        if (YearsOfHistory < 1) throw new InvalidOperationException("Seed:YearsOfHistory must be at least 1.");
        if (string.IsNullOrWhiteSpace(AccountPassword)) throw new InvalidOperationException("Seed:AccountPassword is required.");

        foreach (var (name, value) in new[]
                 {
                     (nameof(SoldFraction), SoldFraction), (nameof(SoldOutVariantFraction), SoldOutVariantFraction),
                     (nameof(ResoldFraction), ResoldFraction), (nameof(LargestTenantShare), LargestTenantShare),
                     (nameof(DeletedFraction), DeletedFraction)
                 })
        {
            if (value is < 0 or > 1) throw new InvalidOperationException($"Seed:{name} must be between 0 and 1.");
        }
    }
}
