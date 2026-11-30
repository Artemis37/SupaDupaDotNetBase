using Database.Seeder.Generation;
using Database.Seeder.Sql;

namespace Database.Seeder.Writers;

/// <summary>
/// Writes the Manufacturer database. Enum values: VehicleType (Motorcycle = 0, Car = 1),
/// VehicleStatus (Available = 0, Sold = 1), BuyRequestStatus (Accepted = 1; the API accepts every request).
/// </summary>
internal static class ManufacturerWriter
{
    private static readonly string[] AuditColumns = ["CreatedBy", "CreatedAt", "UpdatedBy", "UpdatedAt", "IsDeleted"];

    public static async Task WriteAsync(BulkWriter writer, SeedTarget target, SeedData data, int randomSeed)
    {
        var rng = new Random(randomSeed + 1);

        await writer.WriteAsync(target, "Manufacturers", ["Id", "Name", "Country", .. AuditColumns], Manufacturers(data));
        await writer.WriteAsync(target, "VehicleModels", ["Id", "ManufacturerId", "Name", "Type", .. AuditColumns],
            Models(data), keepIdentity: true, orderedBy: "Id");
        await writer.WriteAsync(target, "VehicleVariants", ["Id", "ModelId", "ManufacturerId", "Name", "Price", .. AuditColumns],
            Variants(data), keepIdentity: true, orderedBy: "Id");
        await writer.WriteAsync(target, "Vehicles",
            ["Id", "VariantId", "ManufacturerId", "Vin", "Color", "Status", "SoldToAgencyId", "SoldAt", "ConcurrencyStamp", .. AuditColumns],
            Vehicles(data, rng), keepIdentity: true, orderedBy: "Id");
        await writer.WriteAsync(target, "BuyRequests",
            ["Id", "ManufacturerId", "AgencyId", "Status", "TotalAmount", "RequestedAt", "DecidedAt", .. AuditColumns],
            BuyRequests(data), keepIdentity: true, orderedBy: "Id");
        await writer.WriteAsync(target, "BuyRequestItems", ["Id", "BuyRequestId", "VehicleId", "UnitPrice"],
            BuyRequestItems(data), keepIdentity: true, orderedBy: "Id");
    }

    private static IEnumerable<object?[]> Manufacturers(SeedData data)
    {
        var row = new object?[8];
        foreach (var m in data.Manufacturers)
        {
            row[0] = m.Id;
            row[1] = m.Name;
            row[2] = m.Country;
            SetAudit(row, 3, m.AccountId, m.CreatedAt);
            yield return row;
        }
    }

    private static IEnumerable<object?[]> Models(SeedData data)
    {
        var row = new object?[9];
        foreach (var model in data.Models)
        {
            var m = data.Manufacturers[model.ManufacturerIndex];
            row[0] = model.Id;
            row[1] = m.Id;
            row[2] = model.Name;
            row[3] = model.Type;
            SetAudit(row, 4, m.AccountId, model.CreatedAt);
            yield return row;
        }
    }

    private static IEnumerable<object?[]> Variants(SeedData data)
    {
        var row = new object?[10];
        foreach (var variant in data.Variants)
        {
            var m = data.Manufacturers[variant.ManufacturerIndex];
            row[0] = variant.Id;
            row[1] = variant.ModelId;
            row[2] = m.Id;
            row[3] = variant.Name;
            row[4] = variant.Price;
            SetAudit(row, 5, m.AccountId, variant.CreatedAt);
            yield return row;
        }
    }

    private static IEnumerable<object?[]> Vehicles(SeedData data, Random rng)
    {
        var vehicles = data.Vehicles;
        var row = new object?[14];
        for (int i = 0; i < vehicles.Count; i++)
        {
            var variant = data.Variants[vehicles.Variant[i]];
            var m = data.Manufacturers[variant.ManufacturerIndex];
            int agencyIndex = vehicles.Agency[i];
            bool sold = agencyIndex >= 0;

            DateTime? soldAt = sold ? data.SoldAt(i) : null;
            var createdAt = sold
                ? soldAt!.Value.AddDays(-rng.Next(1, 121)).AddMinutes(-rng.Next(1440))
                : data.Timeline.Recent(rng);
            if (createdAt <= variant.CreatedAt) createdAt = variant.CreatedAt.AddHours(1 + rng.Next(48));

            row[0] = i + 1;
            row[1] = variant.Id;
            row[2] = m.Id;
            row[3] = data.VinOf(i, (soldAt ?? createdAt).Year);
            row[4] = data.Colors[vehicles.Color[i]];
            row[5] = sold ? 1 : 0;
            row[6] = sold ? data.Agencies[agencyIndex].Id : null;
            row[7] = soldAt;
            row[8] = rng.NextGuid();
            row[9] = m.AccountId;
            row[10] = createdAt;

            if (sold)
            {
                row[11] = data.Agencies[agencyIndex].AccountId; // the agency's purchase marks it sold
                row[12] = soldAt;
            }
            else if (vehicles.Deleted[i])
            {
                row[11] = m.AccountId;
                row[12] = createdAt.AddDays(rng.Next(1, 60));
            }
            else
            {
                row[11] = null;
                row[12] = null;
            }

            row[13] = vehicles.Deleted[i];
            yield return row;
        }
    }

    private static IEnumerable<object?[]> BuyRequests(SeedData data)
    {
        var requests = data.BuyRequests;
        var row = new object?[12];
        for (int r = 0; r < requests.Count; r++)
        {
            var agency = data.Agencies[requests.Agency[r]];
            var at = new DateTime(requests.At[r], DateTimeKind.Utc);
            row[0] = r + 1;
            row[1] = data.Manufacturers[requests.Manufacturer[r]].Id;
            row[2] = agency.Id;
            row[3] = 1;
            row[4] = requests.Total[r];
            row[5] = at;
            row[6] = at;
            SetAudit(row, 7, agency.AccountId, at);
            yield return row;
        }
    }

    private static IEnumerable<object?[]> BuyRequestItems(SeedData data)
    {
        var requests = data.BuyRequests;
        var row = new object?[4];
        for (int r = 0; r < requests.Count; r++)
        {
            int end = requests.ItemStart[r] + requests.ItemCount[r];
            for (int position = requests.ItemStart[r]; position < end; position++)
            {
                int vehicle = requests.Items[position];
                row[0] = position + 1;
                row[1] = r + 1;
                row[2] = vehicle + 1;
                row[3] = data.Variants[data.Vehicles.Variant[vehicle]].Price;
                yield return row;
            }
        }
    }

    private static void SetAudit(object?[] row, int offset, int createdBy, DateTime createdAt)
    {
        row[offset] = createdBy;
        row[offset + 1] = createdAt;
        row[offset + 2] = null;
        row[offset + 3] = null;
        row[offset + 4] = false;
    }
}
