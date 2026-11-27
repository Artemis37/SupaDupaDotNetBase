using Manufacturer.Domain.Enums;
using Shared.Application.Interfaces;

namespace Manufacturer.Domain.Models
{
    /// <summary>One physical vehicle unit of a variant.</summary>
    public class Vehicle : IAuditEntity
    {
        public int Id { get; set; }
        public int VariantId { get; set; }

        /// <summary>Copied from the variant to keep ownership checks simple.</summary>
        public Guid ManufacturerId { get; set; }

        public string Vin { get; set; } = string.Empty;
        public string Color { get; set; } = string.Empty;
        public VehicleStatus Status { get; set; } = VehicleStatus.Available;

        public Guid? SoldToAgencyId { get; set; }
        public DateTime? SoldAt { get; set; }

        /// <summary>
        /// Optimistic concurrency token: two buy requests racing for the same unit cannot both succeed.
        /// Must be renewed on every change.
        /// </summary>
        public Guid ConcurrencyStamp { get; set; } = Guid.NewGuid();

        // Audit properties
        public int? CreatedBy { get; set; }
        public DateTime? CreatedAt { get; set; }
        public int? UpdatedBy { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public bool IsDeleted { get; set; }

        public VehicleVariant? Variant { get; set; }
    }
}
