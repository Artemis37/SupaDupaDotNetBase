namespace Database.Seeder.Generation;

// The whole data set is planned in memory first (ids, links, skew), then each database writer streams its rows
// from it. Small tables are lists of objects; the 10M-row tables are parallel arrays to keep memory low (~250 MB).

internal sealed class ManufacturerSeed
{
    public required int Index { get; init; }
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public string? Country { get; init; }
    /// <summary>First 3 VIN characters of every vehicle of this manufacturer.</summary>
    public required string VinCode { get; init; }
    /// <summary>Share of all vehicles. Index 0 is the largest manufacturer.</summary>
    public required double Weight { get; init; }
    public required DateTime CreatedAt { get; init; }
    public required int AccountId { get; init; }
    public required string Username { get; init; }
}

internal sealed class ModelSeed
{
    /// <summary>Same id in the Manufacturer database and in every agency shard's copy. Index = Id - 1.</summary>
    public required int Id { get; init; }
    public required int ManufacturerIndex { get; init; }
    public required string Name { get; init; }
    /// <summary>VehicleType: Motorcycle = 0, Car = 1.</summary>
    public required int Type { get; init; }
    public required DateTime CreatedAt { get; init; }
}

internal sealed class VariantSeed
{
    /// <summary>Index = Id - 1.</summary>
    public required int Id { get; init; }
    public required int ModelId { get; init; }
    public required int ManufacturerIndex { get; init; }
    public required string Name { get; init; }
    public required decimal Price { get; init; }
    /// <summary>VIN characters 4-8 of every vehicle of this variant.</summary>
    public required string VinCode { get; init; }
    /// <summary>All of its vehicles are sold, so it has nothing in stock and drops out of the catalog.</summary>
    public required bool SoldOut { get; init; }
    public required DateTime CreatedAt { get; init; }
}

internal sealed class AgencySeed
{
    public required int Index { get; init; }
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public string? Address { get; init; }
    public required int Shard { get; init; }
    /// <summary>0 = the largest agency on its shard.</summary>
    public required int Rank { get; init; }
    /// <summary>Share of its shard's rows.</summary>
    public required double WeightInShard { get; init; }
    /// <summary>Share of all agency rows (all shards).</summary>
    public required double Weight { get; init; }
    public required DateTime CreatedAt { get; init; }
    public required int AccountId { get; init; }
    public required string Username { get; init; }
}

/// <summary>Manufacturer vehicles. Vehicle id = index + 1.</summary>
internal sealed class VehicleSet
{
    public VehicleSet(int count)
    {
        Count = count;
        Variant = new int[count];
        Serial = new int[count];
        Color = new byte[count];
        Agency = new int[count];
        Deleted = new bool[count];
        BuyRequest = new int[count];
    }

    public int Count { get; }
    /// <summary>Variant index (variant id - 1).</summary>
    public int[] Variant { get; }
    /// <summary>1, 2, 3... per variant; makes the VIN unique.</summary>
    public int[] Serial { get; }
    /// <summary>Index into <see cref="SeedData.Colors"/>.</summary>
    public byte[] Color { get; }
    /// <summary>Agency index it was sold to, or -1 when still available.</summary>
    public int[] Agency { get; }
    public bool[] Deleted { get; }
    /// <summary>Buy request id, or 0 when still available.</summary>
    public int[] BuyRequest { get; }
}

/// <summary>Accepted buy requests in chronological order. Buy request id = index + 1.</summary>
internal sealed class BuyRequestSet
{
    public required int Count { get; init; }
    public required int[] Agency { get; init; }
    public required int[] Manufacturer { get; init; }
    /// <summary>RequestedAt = DecidedAt = SoldAt of its vehicles (ticks, UTC).</summary>
    public required long[] At { get; init; }
    public required decimal[] Total { get; init; }
    /// <summary>Where its vehicles start in <see cref="Items"/>. Items are in buy request order, so item id = position + 1.</summary>
    public required int[] ItemStart { get; init; }
    public required int[] ItemCount { get; init; }
    /// <summary>Vehicle indexes.</summary>
    public required int[] Items { get; init; }
}

internal sealed class SeedData
{
    public required Timeline Timeline { get; init; }
    public required int ShardCount { get; init; }
    public required string[] Colors { get; init; }
    public required List<ManufacturerSeed> Manufacturers { get; init; }
    public required List<ModelSeed> Models { get; init; }
    public required List<VariantSeed> Variants { get; init; }
    public required List<AgencySeed> Agencies { get; init; }
    public required VehicleSet Vehicles { get; init; }
    public required BuyRequestSet BuyRequests { get; init; }

    /// <summary>Same VIN on the manufacturer side and in the agency copy, as long as both pass the same model year.</summary>
    public string VinOf(int vehicle, int modelYear)
    {
        var variant = Variants[Vehicles.Variant[vehicle]];
        return Vin.Build(Manufacturers[variant.ManufacturerIndex].VinCode, variant.VinCode, modelYear, Vehicles.Serial[vehicle]);
    }

    public DateTime SoldAt(int vehicle) => new(BuyRequests.At[Vehicles.BuyRequest[vehicle] - 1], DateTimeKind.Utc);
}
