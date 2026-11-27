using Agency.Domain.Enums;

namespace Agency.Domain.Models
{
    // Local copies of Manufacturer service data. They use the Manufacturer service's ids as primary keys,
    // so the Agency service keeps working (inventory, sales) while the Manufacturer service is down.
    // TODO: keep the copies in sync with the Manufacturer service (events or a periodic sync job).

    /// <summary>Copy of a manufacturer's vehicle model.</summary>
    public class VehicleModel
    {
        public int Id { get; set; }
        public Guid ManufacturerId { get; set; }
        public string ManufacturerName { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public VehicleType Type { get; set; }
        public DateTime SyncedAt { get; set; }

        public List<VehicleVariant> Variants { get; set; } = new();
    }

    /// <summary>Copy of a manufacturer's model variant (kind).</summary>
    public class VehicleVariant
    {
        public int Id { get; set; }
        public int ModelId { get; set; }
        public string Name { get; set; } = string.Empty;

        /// <summary>Manufacturer export price when last synced.</summary>
        public decimal ManufacturerPrice { get; set; }

        public DateTime SyncedAt { get; set; }

        public VehicleModel? Model { get; set; }
    }

    /// <summary>Copy of a vehicle unit bought from a manufacturer.</summary>
    public class Vehicle
    {
        public int Id { get; set; }
        public int VariantId { get; set; }
        public string Vin { get; set; } = string.Empty;
        public string Color { get; set; } = string.Empty;
        public DateTime SyncedAt { get; set; }

        public VehicleVariant? Variant { get; set; }
    }
}
