using Bogus;
using Shared.Infrastructure.Sharding;

namespace Database.Seeder.Generation;

/// <summary>
/// Plans the whole data set in memory: catalog, tenants (with skew), vehicles and the buy requests that sold them.
/// Bogus supplies the realistic text (company names, countries, addresses); plain seeded loops do the 10M-row parts.
/// </summary>
internal static class SeedPlanner
{
    private const string Label = "plan";

    public static SeedData Build(SeedOptions options, IShardResolver shardResolver)
    {
        var rng = new Random(options.RandomSeed);
        var faker = new Faker("en") { Random = new Randomizer(options.RandomSeed) };
        var timeline = new Timeline(options.YearsOfHistory);

        var manufacturers = BuildManufacturers(options, rng, faker, timeline);
        var models = BuildModels(options, rng, faker, manufacturers);
        var variants = BuildVariants(options, rng, models);
        Log.Info(Label, $"{manufacturers.Count:N0} manufacturers, {models.Count:N0} models, {variants.Count:N0} variants");

        var agencies = BuildAgencies(options, rng, faker, timeline, shardResolver, firstAccountId: manufacturers.Count + 1);
        foreach (var shard in agencies.GroupBy(a => a.Shard).OrderBy(g => g.Key))
        {
            Log.Info(Label, $"{shard.Count():N0} agencies on shard {shard.Key + 1}");
        }

        var colors = NameLists.Colors.Select(c => c.Name).ToArray();
        var vehicles = BuildVehicles(options, rng, manufacturers, variants, agencies);
        var buyRequests = BuildBuyRequests(rng, timeline, manufacturers.Count, variants, vehicles);
        Log.Info(Label, $"{vehicles.Count:N0} vehicles, {buyRequests.Items.Length:N0} sold in {buyRequests.Count:N0} buy requests");

        return new SeedData
        {
            Timeline = timeline,
            ShardCount = shardResolver.AllShards.Count,
            Colors = colors,
            Manufacturers = manufacturers,
            Models = models,
            Variants = variants,
            Agencies = agencies,
            Vehicles = vehicles,
            BuyRequests = buyRequests
        };
    }

    private static List<ManufacturerSeed> BuildManufacturers(SeedOptions options, Random rng, Faker faker, Timeline timeline)
    {
        int count = options.Scaled(options.Manufacturers, 3);
        var weights = Distributions.SkewedWeights(count, options.LargestTenantShare);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var vinCodes = new HashSet<string>();
        var result = new List<ManufacturerSeed>(count);

        for (int i = 0; i < count; i++)
        {
            // Real-looking car makers first, then generated company names.
            var name = Distributions.NextUnique(names,
                () => i < 30 ? faker.Vehicle.Manufacturer() : $"{faker.Company.CompanyName()} {rng.Pick(NameLists.ManufacturerSuffixes)}",
                200);

            string vinCode;
            do
            {
                vinCode = string.Concat(Vin.Alphabet[rng.Next(23)], Vin.Alphabet[rng.Next(33)], Vin.Alphabet[rng.Next(33)]);
            } while (!vinCodes.Add(vinCode));

            result.Add(new ManufacturerSeed
            {
                Index = i,
                Id = rng.NextGuid(),
                Name = name,
                Country = rng.Chance(0.1) ? null : faker.Address.Country().Truncate(100),
                VinCode = vinCode,
                Weight = weights[i],
                CreatedAt = timeline.BeforeStart(rng, 60, 400),
                AccountId = i + 1,
                Username = $"manufacturer-{i + 1:D3}"
            });
        }

        return result;
    }

    private static List<ModelSeed> BuildModels(SeedOptions options, Random rng, Faker faker, List<ManufacturerSeed> manufacturers)
    {
        int count = Math.Max(options.Scaled(options.VehicleModels, 1), manufacturers.Count);
        // Bigger manufacturers have more models, but less extremely than they have more vehicles.
        var perManufacturer = Distributions.Allocate(count, manufacturers.Select(m => Math.Sqrt(m.Weight)).ToList(), 1);

        var carNames = NameLists.CarModels
            .Concat(Enumerable.Range(0, 300).Select(_ => faker.Vehicle.Model()))
            .Where(name => name.Length >= 3 && name.Any(char.IsLetter)) // Bogus has a few like "1" or "A4"
            .Distinct()
            .ToArray();

        var result = new List<ModelSeed>(count);
        foreach (var manufacturer in manufacturers)
        {
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int k = 0; k < perManufacturer[manufacturer.Index]; k++)
            {
                bool motorcycle = rng.Chance(0.15);
                var name = Distributions.NextUnique(used, () => motorcycle
                    ? Combine(rng.Pick(NameLists.MotorcycleModels), rng, NameLists.MotorcycleModelSuffixes)
                    : Combine(rng.Pick(carNames), rng, NameLists.CarModelSuffixes), 100);

                result.Add(new ModelSeed
                {
                    Id = result.Count + 1,
                    ManufacturerIndex = manufacturer.Index,
                    Name = name,
                    Type = motorcycle ? 0 : 1,
                    CreatedAt = manufacturer.CreatedAt.AddDays(rng.Next(1, 30)).AddMinutes(rng.Next(1440))
                });
            }
        }

        return result;

        static string Combine(string stem, Random rng, string[] suffixes) => rng.Chance(0.5) ? stem : $"{stem} {rng.Pick(suffixes)}";
    }

    private static List<VariantSeed> BuildVariants(SeedOptions options, Random rng, List<ModelSeed> models)
    {
        int count = Math.Max(options.Scaled(options.VehicleVariants, 1), models.Count);
        var perModel = Distributions.Allocate(count, models.Select(_ => 0.3 + rng.NextDouble()).ToList(), 1);

        var result = new List<VariantSeed>(count);
        foreach (var model in models)
        {
            bool motorcycle = model.Type == 0;
            double u = rng.NextDouble();
            decimal basePrice = motorcycle ? 3_000m + (decimal)(u * u) * 22_000m : 15_000m + (decimal)(u * u) * 75_000m;
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int k = 0; k < perModel[model.Id - 1]; k++)
            {
                var name = Distributions.NextUnique(used, () => motorcycle
                    ? $"{rng.Pick(NameLists.MotorcycleTrims)} {rng.Pick(NameLists.MotorcycleEngines)}"
                    : $"{rng.Pick(NameLists.CarTrims)} {rng.Pick(NameLists.CarPowertrains)}{rng.Pick(NameLists.CarDrivetrains)}", 100);

                decimal price = basePrice * (1m + 0.06m * k + (decimal)rng.NextDouble() * 0.04m);
                int id = result.Count + 1;
                result.Add(new VariantSeed
                {
                    Id = id,
                    ModelId = model.Id,
                    ManufacturerIndex = model.ManufacturerIndex,
                    Name = name,
                    Price = Math.Round(price / 50m) * 50m,
                    VinCode = Vin.Code(id, 5),
                    SoldOut = rng.Chance(options.SoldOutVariantFraction),
                    CreatedAt = model.CreatedAt.AddDays(rng.Next(0, 20)).AddMinutes(rng.Next(1440))
                });
            }
        }

        return result;
    }

    private static List<AgencySeed> BuildAgencies(
        SeedOptions options, Random rng, Faker faker, Timeline timeline, IShardResolver shardResolver, int firstAccountId)
    {
        var shards = shardResolver.AllShards;
        var shardIndex = shards.Select((shard, index) => (shard.Name, index)).ToDictionary(x => x.Name, x => x.index);
        int target = options.Scaled(options.Agencies, shards.Count);

        // Draw agency ids and let the same hash ring as the Agency API decide each one's shard.
        var idsByShard = shards.Select(_ => new List<Guid>()).ToArray();
        int total = 0;
        while (total < target || idsByShard.Any(ids => ids.Count == 0))
        {
            var id = rng.NextGuid();
            idsByShard[shardIndex[shardResolver.Resolve(id).Name]].Add(id);
            total++;
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<AgencySeed>(total);
        for (int shard = 0; shard < shards.Count; shard++)
        {
            var ids = idsByShard[shard];
            var weights = Distributions.SkewedWeights(ids.Count, options.LargestTenantShare);
            double shardShare = (double)ids.Count / total;

            for (int rank = 0; rank < ids.Count; rank++)
            {
                int index = result.Count;
                result.Add(new AgencySeed
                {
                    Index = index,
                    Id = ids[rank],
                    Name = Distributions.NextUnique(names, () => $"{faker.Company.CompanyName()} {rng.Pick(NameLists.AgencySuffixes)}", 200),
                    Address = rng.Chance(0.15) ? null : faker.Address.FullAddress().Truncate(300),
                    Shard = shard,
                    Rank = rank,
                    WeightInShard = weights[rank],
                    Weight = weights[rank] * shardShare,
                    CreatedAt = timeline.BeforeStart(rng, 30, 400),
                    AccountId = firstAccountId + index,
                    Username = $"agency-s{shard + 1}-{rank + 1:D4}"
                });
            }
        }

        return result;
    }

    private static VehicleSet BuildVehicles(
        SeedOptions options, Random rng, List<ManufacturerSeed> manufacturers, List<VariantSeed> variants, List<AgencySeed> agencies)
    {
        // A variant's share = its manufacturer's share split unevenly across that manufacturer's variants.
        var spread = variants.Select(_ => 0.05 + Math.Pow(rng.NextDouble(), 2)).ToArray();
        var spreadByManufacturer = new double[manufacturers.Count];
        for (int v = 0; v < variants.Count; v++) spreadByManufacturer[variants[v].ManufacturerIndex] += spread[v];

        var variantWeights = new double[variants.Count];
        double soldOutShare = 0;
        for (int v = 0; v < variants.Count; v++)
        {
            int m = variants[v].ManufacturerIndex;
            variantWeights[v] = manufacturers[m].Weight * spread[v] / spreadByManufacturer[m];
            if (variants[v].SoldOut) soldOutShare += variantWeights[v];
        }

        // Sold-out variants are all sold; the others are sold at the rate that brings the total to SoldFraction.
        double soldRate = soldOutShare >= 1 ? 0 : Math.Clamp((options.SoldFraction - soldOutShare) / (1 - soldOutShare), 0, 1);

        var variantPicker = new WeightedPicker(variantWeights);
        var agencyPicker = new WeightedPicker(agencies.Select(a => a.Weight).ToList());
        var colorPicker = new WeightedPicker(NameLists.Colors.Select(c => c.Weight).ToList());
        var serials = new int[variants.Count];

        var vehicles = new VehicleSet(options.Scaled(options.Vehicles, 1_000));
        for (int i = 0; i < vehicles.Count; i++)
        {
            int v = variantPicker.Pick(rng);
            vehicles.Variant[i] = v;
            vehicles.Serial[i] = ++serials[v];
            vehicles.Color[i] = (byte)colorPicker.Pick(rng);

            bool sold = variants[v].SoldOut || rng.Chance(soldRate);
            vehicles.Agency[i] = sold ? agencyPicker.Pick(rng) : -1;
            vehicles.Deleted[i] = !sold && rng.Chance(options.DeletedFraction);
        }

        return vehicles;
    }

    private static BuyRequestSet BuildBuyRequests(
        Random rng, Timeline timeline, int manufacturerCount, List<VariantSeed> variants, VehicleSet vehicles)
    {
        // Group sold vehicles by (agency, manufacturer): a buy request only holds one manufacturer's vehicles.
        var groups = new Dictionary<long, List<int>>();
        int soldCount = 0;
        for (int i = 0; i < vehicles.Count; i++)
        {
            int agency = vehicles.Agency[i];
            if (agency < 0) continue;

            long key = (long)agency * manufacturerCount + variants[vehicles.Variant[i]].ManufacturerIndex;
            if (!groups.TryGetValue(key, out var list)) groups[key] = list = new List<int>();
            list.Add(i);
            soldCount++;
        }

        var keys = groups.Keys.ToArray();
        Array.Sort(keys);

        var agencyOf = new List<int>();
        var manufacturerOf = new List<int>();
        var at = new List<long>();
        var start = new List<int>();
        var size = new List<int>();
        var items = new List<int>(soldCount);
        foreach (var key in keys)
        {
            var list = groups[key];
            // Same-variant vehicles next to each other, so most requests are "N units of variant X", like the API's buy flow.
            list.Sort((x, y) =>
            {
                int byVariant = vehicles.Variant[x].CompareTo(vehicles.Variant[y]);
                return byVariant != 0 ? byVariant : x.CompareTo(y);
            });

            for (int i = 0; i < list.Count;)
            {
                int take = Math.Min(rng.Next(1, 10), list.Count - i);
                agencyOf.Add((int)(key / manufacturerCount));
                manufacturerOf.Add((int)(key % manufacturerCount));
                at.Add(timeline.Recent(rng).Ticks);
                start.Add(items.Count);
                size.Add(take);
                for (int j = 0; j < take; j++) items.Add(list[i + j]);
                i += take;
            }
        }

        // Number the requests in time order, so ids grow with dates like rows inserted by the API.
        int count = at.Count;
        var order = Enumerable.Range(0, count).ToArray();
        var sortedAt = at.ToArray();
        Array.Sort(sortedAt, order);

        var result = new BuyRequestSet
        {
            Count = count,
            Agency = new int[count],
            Manufacturer = new int[count],
            At = sortedAt,
            Total = new decimal[count],
            ItemStart = new int[count],
            ItemCount = new int[count],
            Items = new int[items.Count]
        };

        int position = 0;
        for (int r = 0; r < count; r++)
        {
            int old = order[r];
            result.Agency[r] = agencyOf[old];
            result.Manufacturer[r] = manufacturerOf[old];
            result.ItemStart[r] = position;
            result.ItemCount[r] = size[old];

            decimal total = 0;
            for (int j = 0; j < size[old]; j++)
            {
                int vehicle = items[start[old] + j];
                result.Items[position++] = vehicle;
                vehicles.BuyRequest[vehicle] = r + 1;
                total += variants[vehicles.Variant[vehicle]].Price;
            }

            result.Total[r] = total;
        }

        return result;
    }
}
