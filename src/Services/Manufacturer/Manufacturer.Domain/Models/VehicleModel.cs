using Manufacturer.Domain.Enums;
using Shared.Application.Interfaces;

namespace Manufacturer.Domain.Models
{
    /// <summary>A vehicle model, e.g. "Civic". Has one or more variants.</summary>
    public class VehicleModel : IAuditEntity
    {
        public int Id { get; set; }
        public Guid ManufacturerId { get; set; }
        public string Name { get; set; } = string.Empty;
        public VehicleType Type { get; set; }

        // Audit properties
        public int? CreatedBy { get; set; }
        public DateTime? CreatedAt { get; set; }
        public int? UpdatedBy { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public bool IsDeleted { get; set; }

        public ManufacturerProfile? Manufacturer { get; set; }
        public List<VehicleVariant> Variants { get; set; } = new();
    }
}
