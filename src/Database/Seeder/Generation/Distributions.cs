namespace Database.Seeder.Generation;

/// <summary>Skewed weights, weighted picking and other random helpers. Every random value comes from a seeded <see cref="Random"/>.</summary>
internal static class Distributions
{
    /// <summary>
    /// Index 0 gets <paramref name="largestShare"/>; the rest follow a Zipf curve (the 2nd gets twice the 3rd, ...).
    /// That gives one very large tenant, a few medium ones and a long tail of small ones.
    /// </summary>
    public static double[] SkewedWeights(int count, double largestShare)
    {
        var weights = new double[count];
        if (count == 1)
        {
            weights[0] = 1;
            return weights;
        }

        weights[0] = largestShare;
        double harmonic = 0;
        for (int k = 1; k < count; k++) harmonic += 1.0 / k;
        for (int k = 1; k < count; k++) weights[k] = (1 - largestShare) / k / harmonic;
        return weights;
    }

    /// <summary>Splits <paramref name="total"/> by weight (largest remainder), giving every slot at least <paramref name="minimum"/>.</summary>
    public static int[] Allocate(int total, IReadOnlyList<double> weights, int minimum)
    {
        int n = weights.Count;
        int remaining = total - minimum * n;
        if (remaining < 0) throw new InvalidOperationException($"Cannot give {n} slots at least {minimum} each out of {total}.");

        var result = new int[n];
        var fractions = new (double Fraction, int Index)[n];
        double sum = weights.Sum();
        int assigned = 0;
        for (int i = 0; i < n; i++)
        {
            double exact = remaining * weights[i] / sum;
            int whole = (int)exact;
            result[i] = minimum + whole;
            assigned += whole;
            fractions[i] = (exact - whole, i);
        }

        foreach (var (_, index) in fractions.OrderByDescending(f => f.Fraction).ThenBy(f => f.Index).Take(remaining - assigned))
        {
            result[index]++;
        }

        return result;
    }

    public static Guid NextGuid(this Random rng)
    {
        Span<byte> bytes = stackalloc byte[16];
        rng.NextBytes(bytes);
        bytes[7] = (byte)((bytes[7] & 0x0F) | 0x40); // version 4
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80); // RFC 4122 variant
        return new Guid(bytes);
    }

    public static bool Chance(this Random rng, double probability) => rng.NextDouble() < probability;

    public static T Pick<T>(this Random rng, IReadOnlyList<T> items) => items[rng.Next(items.Count)];

    public static string Truncate(this string value, int maxLength) => value.Length <= maxLength ? value : value[..maxLength];

    /// <summary>Calls <paramref name="next"/> until it returns a value not in <paramref name="used"/>, then appends a number.</summary>
    public static string NextUnique(HashSet<string> used, Func<string> next, int maxLength)
    {
        for (int attempt = 0; attempt < 20; attempt++)
        {
            var candidate = next().Truncate(maxLength);
            if (used.Add(candidate)) return candidate;
        }

        var stem = next();
        for (int n = 2; ; n++)
        {
            var suffix = " " + n;
            var candidate = stem.Truncate(maxLength - suffix.Length) + suffix;
            if (used.Add(candidate)) return candidate;
        }
    }
}

/// <summary>Picks an index with probability proportional to its weight (binary search over cumulative weights).</summary>
internal sealed class WeightedPicker
{
    private readonly double[] _cumulative;

    public WeightedPicker(IReadOnlyList<double> weights)
    {
        if (weights.Count == 0) throw new ArgumentException("At least one weight is required.", nameof(weights));

        _cumulative = new double[weights.Count];
        double sum = 0;
        for (int i = 0; i < weights.Count; i++)
        {
            sum += weights[i];
            _cumulative[i] = sum;
        }

        for (int i = 0; i < _cumulative.Length; i++) _cumulative[i] /= sum;
        _cumulative[^1] = 1.0;
    }

    public int Pick(Random rng)
    {
        int index = Array.BinarySearch(_cumulative, rng.NextDouble());
        if (index < 0) index = ~index;
        return Math.Min(index, _cumulative.Length - 1);
    }
}

/// <summary>The time window the data covers: <see cref="Start"/> is N years ago, <see cref="End"/> is today (UTC midnight).</summary>
internal sealed class Timeline
{
    public Timeline(int years)
    {
        End = DateTime.SpecifyKind(DateTime.UtcNow.Date, DateTimeKind.Utc);
        Start = End.AddYears(-years);
    }

    public DateTime Start { get; }
    public DateTime End { get; }

    /// <summary>A moment in the window, more likely recent than old (density grows linearly toward today), like a growing business.</summary>
    public DateTime Recent(Random rng) => new(Start.Ticks + (long)(Math.Sqrt(rng.NextDouble()) * (End.Ticks - Start.Ticks)), DateTimeKind.Utc);

    /// <summary>A moment between <paramref name="minDays"/> and <paramref name="maxDays"/> days before the window starts.</summary>
    public DateTime BeforeStart(Random rng, int minDays, int maxDays) =>
        Start.AddDays(-rng.Next(minDays, maxDays + 1)).AddSeconds(-rng.Next(86_400));
}
