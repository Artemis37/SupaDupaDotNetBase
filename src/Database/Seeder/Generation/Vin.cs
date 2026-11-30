namespace Database.Seeder.Generation;

/// <summary>
/// Builds realistic 17-character VINs that are unique by construction:
/// manufacturer code (3) + variant code (5) + check digit (1) + model year (1) + serial (7, the first as a letter/digit).
/// Every vehicle of a manufacturer shares the first 3 characters and every vehicle of a variant the first 8, so
/// <c>LIKE '%...%'</c> searches can match millions of rows, a few, or none.
/// </summary>
internal static class Vin
{
    /// <summary>The 33 characters a VIN may use (no I, O or Q).</summary>
    public const string Alphabet = "ABCDEFGHJKLMNPRSTUVWXYZ0123456789";

    private const string YearCodes = "ABCDEFGHJKLMNPRSTVWXY123456789"; // 30-year cycle; 2010 = A, 2026 = T
    private static readonly int[] Weights = [8, 7, 6, 5, 4, 3, 2, 10, 0, 9, 8, 7, 6, 5, 4, 3, 2];

    /// <summary>Encodes <paramref name="value"/> in base 33 using <paramref name="length"/> VIN characters.</summary>
    public static string Code(int value, int length)
    {
        Span<char> chars = stackalloc char[length];
        for (int i = length - 1; i >= 0; i--)
        {
            chars[i] = Alphabet[value % Alphabet.Length];
            value /= Alphabet.Length;
        }

        if (value != 0) throw new InvalidOperationException($"Value does not fit in {length} VIN characters.");
        return new string(chars);
    }

    public static string Build(string manufacturerCode, string variantCode, int modelYear, int serial)
    {
        if (serial / 1_000_000 >= Alphabet.Length) throw new InvalidOperationException("Too many vehicles for one variant to give each a unique VIN.");

        Span<char> vin = stackalloc char[17];
        manufacturerCode.AsSpan().CopyTo(vin);
        variantCode.AsSpan().CopyTo(vin[3..]);
        vin[9] = YearCodes[((modelYear - 1980) % 30 + 30) % 30];
        vin[10] = Alphabet[serial / 1_000_000];
        (serial % 1_000_000).TryFormat(vin[11..], out _, "D6");
        vin[8] = '0';
        vin[8] = CheckDigit(vin);
        return new string(vin);
    }

    private static char CheckDigit(ReadOnlySpan<char> vin)
    {
        int sum = 0;
        for (int i = 0; i < 17; i++) sum += Transliterate(vin[i]) * Weights[i];
        int remainder = sum % 11;
        return remainder == 10 ? 'X' : (char)('0' + remainder);
    }

    private static int Transliterate(char c) => c switch
    {
        >= '0' and <= '9' => c - '0',
        'A' or 'J' => 1,
        'B' or 'K' or 'S' => 2,
        'C' or 'L' or 'T' => 3,
        'D' or 'M' or 'U' => 4,
        'E' or 'N' or 'V' => 5,
        'F' or 'W' => 6,
        'G' or 'P' or 'X' => 7,
        'H' or 'Y' => 8,
        'R' or 'Z' => 9,
        _ => throw new ArgumentOutOfRangeException(nameof(c), c, "Not a VIN character.")
    };
}
