using Manufacturer.Domain.Enums;
using Shared.Application.Interfaces;

namespace Manufacturer.Domain.Models
{
    /// <summary>
    /// An agency's request to buy vehicles from a manufacturer.
    /// For now requests are accepted immediately when stock is sufficient.
    /// </summary>
    public class BuyRequest : IAuditEntity
    {
        public int Id { get; set; }
        public Guid ManufacturerId { get; set; }
        public Guid AgencyId { get; set; }
        public BuyRequestStatus Status { get; set; }
        public decimal TotalAmount { get; set; }
        public DateTime RequestedAt { get; set; }
        public DateTime? DecidedAt { get; set; }

        // Audit properties
        public int? CreatedBy { get; set; }
        public DateTime? CreatedAt { get; set; }
        public int? UpdatedBy { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public bool IsDeleted { get; set; }

        public ManufacturerProfile? Manufacturer { get; set; }
        public List<BuyRequestItem> Items { get; set; } = new();
    }

    public class BuyRequestItem
    {
        public int Id { get; set; }
        public int BuyRequestId { get; set; }
        public int VehicleId { get; set; }

        /// <summary>Variant price at the moment of the sale.</summary>
        public decimal UnitPrice { get; set; }

        public BuyRequest? BuyRequest { get; set; }
        public Vehicle? Vehicle { get; set; }
    }
}
