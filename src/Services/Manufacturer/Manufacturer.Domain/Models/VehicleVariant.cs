using Shared.Application.Interfaces;

namespace Manufacturer.Domain.Models
{
    /// <summary>
    /// A kind of a model (trim/edition), e.g. "Civic RS 1.5 Turbo", with its export price.
    /// Agencies buy vehicles of a variant.
    /// </summary>
    public class VehicleVariant : IAuditEntity
    {
        public int Id { get; set; }
        public int ModelId { get; set; }

        /// <summary>Copied from the model to keep ownership checks simple.</summary>
        public Guid ManufacturerId { get; set; }

        public string Name { get; set; } = string.Empty;
        public decimal Price { get; set; }

        // Audit properties
        public int? CreatedBy { get; set; }
        public DateTime? CreatedAt { get; set; }
        public int? UpdatedBy { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public bool IsDeleted { get; set; }

        public VehicleModel? Model { get; set; }
        public List<Vehicle> Vehicles { get; set; } = new();
    }
}
