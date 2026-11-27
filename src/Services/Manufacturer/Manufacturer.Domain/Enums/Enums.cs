namespace Manufacturer.Domain.Enums
{
    public enum VehicleType
    {
        Motorcycle = 0,
        Car = 1
    }

    public enum VehicleStatus
    {
        /// <summary>In the manufacturer's stock and can be exported to an agency.</summary>
        Available = 0,

        /// <summary>Exported to an agency through an accepted buy request.</summary>
        Sold = 1
    }

    public enum BuyRequestStatus
    {
        Pending = 0,
        Accepted = 1,
        Rejected = 2
    }
}
