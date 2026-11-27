namespace Manufacturer.Application.Commands;

internal static class VehicleValidation
{
    /// <summary>17 characters, digits and capital letters except I, O and Q (ISO 3779).</summary>
    public const string VinPattern = "^[A-HJ-NPR-Z0-9]{17}$";

    public const string VinErrorMessage = "VIN must be 17 characters (digits and capital letters except I, O, Q)";
}
