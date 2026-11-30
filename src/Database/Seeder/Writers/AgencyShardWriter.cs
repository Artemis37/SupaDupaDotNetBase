using Bogus;
using Database.Seeder.Generation;
using Database.Seeder.Sql;

namespace Database.Seeder.Writers;

/// <summary>
/// Writes one agency shard: the agencies the hash ring puts on it, the catalog copies, their customers, their stock
/// (one row per vehicle bought from a manufacturer) and the Import/Sale transactions, the way the Agency API would.
/// Enum values: ImportedVehicleStatus (InStock = 0, Sold = 1), TransactionType (Import = 0, Sale = 1).
/// </summary>
internal static class AgencyShardWriter
{
    private static readonly string[] AuditColumns = ["CreatedBy", "CreatedAt", "UpdatedBy", "UpdatedAt", "IsDeleted"];
    private static readonly long MaxResaleDelay = TimeSpan.FromDays(180).Ticks;

    public static async Task WriteAsync(BulkWriter writer, SeedTarget target, SeedData data, SeedOptions options, int shard)
    {
        var rng = new Random(options.RandomSeed + 1000 + shard);
        var agencies = data.Agencies.Where(a => a.Shard == shard).ToList();
        var stock = PlanStock(data, shard, rng);
        var customers = PlanCustomers(data, options, agencies, rng);
        PlanSales(data, options, stock, customers, rng);

        Log.Info(target.Label,
            $"{agencies.Count:N0} agencies, {customers.Count:N0} customers, {stock.Count:N0} stock rows, {stock.SoldCount:N0} sold to customers");

        await writer.WriteAsync(target, "Agencies", ["Id", "Name", "Address", .. AuditColumns], Agencies(agencies));
        await writer.WriteAsync(target, "VehicleModels", ["Id", "ManufacturerId", "ManufacturerName", "Name", "Type", "SyncedAt"],
            ModelCopies(data, stock), orderedBy: "Id");
        await writer.WriteAsync(target, "VehicleVariants", ["Id", "ModelId", "Name", "ManufacturerPrice", "SyncedAt"],
            VariantCopies(data, stock), orderedBy: "Id");
        await writer.WriteAsync(target, "Vehicles", ["Id", "VariantId", "Vin", "Color", "SyncedAt"],
            VehicleCopies(data, stock), orderedBy: "Id");
        await writer.WriteAsync(target, "Customers", ["Id", "AgencyId", "FullName", "Email", "PhoneNumber", .. AuditColumns],
            Customers(data, options, customers, shard, rng), keepIdentity: true, orderedBy: "Id");
        await writer.WriteAsync(target, "ImportedVehicles",
            ["Id", "AgencyId", "VehicleId", "BuyRequestId", "PurchasePrice", "SalePrice", "Status", "ImportedAt", "SoldAt", "CustomerId",
             "ConcurrencyStamp", .. AuditColumns],
            ImportedVehicles(data, stock, rng), keepIdentity: true, orderedBy: "Id");
        await writer.WriteAsync(target, "VehicleTransactions",
            ["Id", "AgencyId", "ImportedVehicleId", "Type", "Amount", "OccurredAt", "BuyRequestId", "CustomerId", .. AuditColumns],
            Transactions(data, stock), keepIdentity: true, orderedBy: "Id");
    }

    // ---- Planning -----------------------------------------------------------------------------------------------

    /// <summary>The shard's stock rows: every vehicle its agencies bought, in purchase order (stock id = index + 1).</summary>
    private sealed class Stock
    {
        public int Count => Vehicle.Count;
        public List<int> Vehicle { get; } = new();
        public List<int> BuyRequest { get; } = new();
        public long[] ImportedAt { get; set; } = [];
        public long[] SoldAt { get; set; } = [];
        public int[] CustomerId { get; set; } = [];
        public decimal[] SalePrice { get; set; } = [];
        public int SoldCount { get; set; }
    }

    /// <summary>The shard's customers in creation order (customer id = index + 1), and each agency's customers.</summary>
    private sealed class CustomerPlan
    {
        public required int[] Agency { get; init; }
        public required long[] CreatedAt { get; init; }
        public required Dictionary<int, List<int>> ByAgency { get; init; }
        public int Count => Agency.Length;
    }

    private static Stock PlanStock(SeedData data, int shard, Random rng)
    {
        var requests = data.BuyRequests;
        var stock = new Stock();
        for (int r = 0; r < requests.Count; r++)
        {
            if (data.Agencies[requests.Agency[r]].Shard != shard) continue;

            int end = requests.ItemStart[r] + requests.ItemCount[r];
            for (int position = requests.ItemStart[r]; position < end; position++)
            {
                stock.Vehicle.Add(requests.Items[position]);
                stock.BuyRequest.Add(r);
            }
        }

        // The Agency API saves the stock right after the manufacturer accepts the buy request.
        stock.ImportedAt = new long[stock.Count];
        for (int k = 0; k < stock.Count; k++)
        {
            stock.ImportedAt[k] = requests.At[stock.BuyRequest[k]] + rng.Next(50, 900) * TimeSpan.TicksPerMillisecond;
        }

        return stock;
    }

    private static CustomerPlan PlanCustomers(SeedData data, SeedOptions options, List<AgencySeed> agencies, Random rng)
    {
        int count = Math.Max(options.Scaled(options.CustomersPerShard, 1), agencies.Count);
        var agencyOf = new int[count];
        var createdAt = new long[count];

        // Every agency gets at least one customer; the rest follow the agencies' skew.
        int c = 0;
        foreach (var agency in agencies) agencyOf[c++] = agency.Index;
        var picker = new WeightedPicker(agencies.Select(a => a.WeightInShard).ToList());
        for (; c < count; c++) agencyOf[c] = agencies[picker.Pick(rng)].Index;
        for (int i = 0; i < count; i++) createdAt[i] = data.Timeline.Recent(rng).Ticks;

        // Ids in creation order, like rows inserted by the API.
        Array.Sort(createdAt, agencyOf);

        var byAgency = agencies.ToDictionary(a => a.Index, _ => new List<int>());
        for (int i = 0; i < count; i++) byAgency[agencyOf[i]].Add(i);

        return new CustomerPlan { Agency = agencyOf, CreatedAt = createdAt, ByAgency = byAgency };
    }

    /// <summary>Some stock is sold on to one of the agency's customers who already existed at the time of the sale.</summary>
    private static void PlanSales(SeedData data, SeedOptions options, Stock stock, CustomerPlan customers, Random rng)
    {
        stock.SoldAt = new long[stock.Count];
        stock.CustomerId = new int[stock.Count];
        stock.SalePrice = new decimal[stock.Count];
        long end = data.Timeline.End.Ticks;

        for (int k = 0; k < stock.Count; k++)
        {
            if (!rng.Chance(options.ResoldFraction)) continue;

            long soldAt = stock.ImportedAt[k] + TimeSpan.TicksPerHour + (long)(rng.NextDouble() * MaxResaleDelay);
            if (soldAt > end) continue;

            var candidates = customers.ByAgency[data.BuyRequests.Agency[stock.BuyRequest[k]]];
            int existing = CountCreatedBefore(candidates, customers.CreatedAt, soldAt);
            if (existing == 0) continue;

            decimal purchasePrice = data.Variants[data.Vehicles.Variant[stock.Vehicle[k]]].Price;
            stock.SoldAt[k] = soldAt;
            stock.CustomerId[k] = candidates[rng.Next(existing)] + 1;
            stock.SalePrice[k] = Math.Round(purchasePrice * (1.05m + (decimal)rng.NextDouble() * 0.2m) / 10m) * 10m;
            stock.SoldCount++;
        }
    }

    private static int CountCreatedBefore(List<int> customerIndexes, long[] createdAt, long moment)
    {
        int low = 0, high = customerIndexes.Count;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (createdAt[customerIndexes[middle]] <= moment) low = middle + 1;
            else high = middle;
        }

        return low;
    }

    // ---- Rows ---------------------------------------------------------------------------------------------------

    private static IEnumerable<object?[]> Agencies(List<AgencySeed> agencies)
    {
        var row = new object?[8];
        foreach (var agency in agencies)
        {
            row[0] = agency.Id;
            row[1] = agency.Name;
            row[2] = agency.Address;
            SetAudit(row, 3, agency.AccountId, agency.CreatedAt);
            yield return row;
        }
    }

    /// <summary>Copies of the models and variants the shard's agencies bought, synced at their latest purchase.</summary>
    private static (long[] Models, long[] Variants) LatestSync(SeedData data, Stock stock)
    {
        var models = new long[data.Models.Count];
        var variants = new long[data.Variants.Count];
        for (int k = 0; k < stock.Count; k++)
        {
            int v = data.Vehicles.Variant[stock.Vehicle[k]];
            int m = data.Variants[v].ModelId - 1;
            variants[v] = Math.Max(variants[v], stock.ImportedAt[k]);
            models[m] = Math.Max(models[m], stock.ImportedAt[k]);
        }

        return (models, variants);
    }

    private static IEnumerable<object?[]> ModelCopies(SeedData data, Stock stock)
    {
        var (models, _) = LatestSync(data, stock);
        var row = new object?[6];
        foreach (var model in data.Models)
        {
            long synced = models[model.Id - 1];
            if (synced == 0) continue;

            var m = data.Manufacturers[model.ManufacturerIndex];
            row[0] = model.Id;
            row[1] = m.Id;
            row[2] = m.Name;
            row[3] = model.Name;
            row[4] = model.Type;
            row[5] = new DateTime(synced, DateTimeKind.Utc);
            yield return row;
        }
    }

    private static IEnumerable<object?[]> VariantCopies(SeedData data, Stock stock)
    {
        var (_, variants) = LatestSync(data, stock);
        var row = new object?[5];
        foreach (var variant in data.Variants)
        {
            long synced = variants[variant.Id - 1];
            if (synced == 0) continue;

            row[0] = variant.Id;
            row[1] = variant.ModelId;
            row[2] = variant.Name;
            row[3] = variant.Price;
            row[4] = new DateTime(synced, DateTimeKind.Utc);
            yield return row;
        }
    }

    private static IEnumerable<object?[]> VehicleCopies(SeedData data, Stock stock)
    {
        // Sorted by vehicle id (the clustered key), not by purchase.
        var vehicleIds = stock.Vehicle.ToArray();
        var stockIndexes = Enumerable.Range(0, stock.Count).ToArray();
        Array.Sort(vehicleIds, stockIndexes);

        var row = new object?[5];
        for (int i = 0; i < vehicleIds.Length; i++)
        {
            int vehicle = vehicleIds[i];
            row[0] = vehicle + 1;
            row[1] = data.Variants[data.Vehicles.Variant[vehicle]].Id;
            row[2] = data.VinOf(vehicle, data.SoldAt(vehicle).Year);
            row[3] = data.Colors[data.Vehicles.Color[vehicle]];
            row[4] = new DateTime(stock.ImportedAt[stockIndexes[i]], DateTimeKind.Utc);
            yield return row;
        }
    }

    /// <summary>Bogus fills in the text: names, emails and phone numbers from several locales, some long, some missing.</summary>
    private static IEnumerable<object?[]> Customers(SeedData data, SeedOptions options, CustomerPlan customers, int shard, Random rng)
    {
        var locales = NameLists.CustomerLocales;
        var fakers = locales
            .Select((l, i) => new Faker(l.Locale) { Random = new Randomizer(options.RandomSeed + 5000 + shard * 100 + i) })
            .ToArray();
        var localePicker = new WeightedPicker(locales.Select(l => l.Weight).ToList());
        var agencies = data.Agencies;

        var row = new object?[10];
        for (int i = 0; i < customers.Count; i++)
        {
            var f = fakers[localePicker.Pick(rng)];
            var firstName = f.Name.FirstName();
            var lastName = f.Name.LastName();
            var fullName = rng.Chance(0.03)
                ? $"{firstName} {f.Name.FirstName()} {lastName}-{f.Name.LastName()}"
                : $"{firstName} {lastName}";
            var createdAt = new DateTime(customers.CreatedAt[i], DateTimeKind.Utc);
            bool deleted = rng.Chance(options.DeletedFraction);
            var agency = agencies[customers.Agency[i]];

            row[0] = i + 1;
            row[1] = agency.Id;
            row[2] = fullName.Truncate(200);
            row[3] = rng.Chance(0.3) ? null : f.Internet.Email(firstName, lastName).Truncate(254);
            row[4] = rng.Chance(0.1) ? null : f.Phone.PhoneNumber().Truncate(30);
            row[5] = agency.AccountId;
            row[6] = createdAt;
            row[7] = deleted ? agency.AccountId : null;
            row[8] = deleted ? createdAt.AddDays(rng.Next(1, 90)) : null;
            row[9] = deleted;
            yield return row;
        }
    }

    private static IEnumerable<object?[]> ImportedVehicles(SeedData data, Stock stock, Random rng)
    {
        var row = new object?[16];
        for (int k = 0; k < stock.Count; k++)
        {
            int vehicle = stock.Vehicle[k];
            var agency = data.Agencies[data.BuyRequests.Agency[stock.BuyRequest[k]]];
            bool sold = stock.SoldAt[k] != 0;
            var importedAt = new DateTime(stock.ImportedAt[k], DateTimeKind.Utc);
            DateTime? soldAt = sold ? new DateTime(stock.SoldAt[k], DateTimeKind.Utc) : null;

            row[0] = k + 1;
            row[1] = agency.Id;
            row[2] = vehicle + 1;
            row[3] = stock.BuyRequest[k] + 1;
            row[4] = data.Variants[data.Vehicles.Variant[vehicle]].Price;
            row[5] = sold ? stock.SalePrice[k] : null;
            row[6] = sold ? 1 : 0;
            row[7] = importedAt;
            row[8] = soldAt;
            row[9] = sold ? stock.CustomerId[k] : null;
            row[10] = rng.NextGuid();
            row[11] = agency.AccountId;
            row[12] = importedAt;
            row[13] = sold ? agency.AccountId : null;
            row[14] = soldAt;
            row[15] = false;
            yield return row;
        }
    }

    /// <summary>An Import transaction per stock row and a Sale transaction per resale, numbered in time order.</summary>
    private static IEnumerable<object?[]> Transactions(SeedData data, Stock stock)
    {
        int count = stock.Count + stock.SoldCount;
        var occurredAt = new long[count];
        var events = new int[count]; // stock index * 2 + transaction type
        int e = 0;
        for (int k = 0; k < stock.Count; k++)
        {
            occurredAt[e] = stock.ImportedAt[k];
            events[e++] = k * 2;
            if (stock.SoldAt[k] == 0) continue;
            occurredAt[e] = stock.SoldAt[k];
            events[e++] = k * 2 + 1;
        }

        Array.Sort(occurredAt, events);

        var row = new object?[13];
        for (int i = 0; i < count; i++)
        {
            int k = events[i] / 2;
            bool sale = events[i] % 2 == 1;
            var agency = data.Agencies[data.BuyRequests.Agency[stock.BuyRequest[k]]];
            var at = new DateTime(occurredAt[i], DateTimeKind.Utc);

            row[0] = i + 1;
            row[1] = agency.Id;
            row[2] = k + 1;
            row[3] = sale ? 1 : 0;
            row[4] = sale ? stock.SalePrice[k] : data.Variants[data.Vehicles.Variant[stock.Vehicle[k]]].Price;
            row[5] = at;
            row[6] = sale ? null : stock.BuyRequest[k] + 1;
            row[7] = sale ? stock.CustomerId[k] : null;
            SetAudit(row, 8, agency.AccountId, at);
            yield return row;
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
