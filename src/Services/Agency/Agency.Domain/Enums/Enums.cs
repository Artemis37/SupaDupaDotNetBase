namespace Agency.Domain.Enums
{
    /// <summary>Same values as the Manufacturer service's VehicleType.</summary>
    public enum VehicleType
    {
        Motorcycle = 0,
        Car = 1
    }

    public enum ImportedVehicleStatus
    {
        InStock = 0,
        Sold = 1,

        /// <summary>Held for an order of the Sales service.</summary>
        Reserved = 2
    }

    public enum TransactionType
    {
        /// <summary>The agency bought the vehicle from a manufacturer.</summary>
        Import = 0,

        /// <summary>The agency sold the vehicle to a customer.</summary>
        Sale = 1
    }
}
