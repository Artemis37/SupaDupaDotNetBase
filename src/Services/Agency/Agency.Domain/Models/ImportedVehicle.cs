using Agency.Domain.Enums;
using Agency.Domain.Interfaces;
using Shared.Application.Interfaces;

namespace Agency.Domain.Models
{
    /// <summary>A vehicle the agency imported from a manufacturer and keeps in stock until it is sold.</summary>
    public class ImportedVehicle : IAgencyOwned, IAuditEntity
    {
        public int Id { get; set; }
        public Guid AgencyId { get; set; }
        public int VehicleId { get; set; }

        /// <summary>Id of the buy request in the Manufacturer service.</summary>
        public int BuyRequestId { get; set; }

        public decimal PurchasePrice { get; set; }
        public decimal? SalePrice { get; set; }
        public ImportedVehicleStatus Status { get; set; } = ImportedVehicleStatus.InStock;
        public DateTime ImportedAt { get; set; }
        public DateTime? SoldAt { get; set; }
        public int? CustomerId { get; set; }

        /// <summary>Id of the order in the Sales service that reserved the vehicle.</summary>
        public int? ReservedByOrderId { get; set; }

        /// <summary>Optimistic concurrency token so a vehicle cannot be sold twice concurrently.</summary>
        public Guid ConcurrencyStamp { get; set; } = Guid.NewGuid();

        // Audit properties
        public int? CreatedBy { get; set; }
        public DateTime? CreatedAt { get; set; }
        public int? UpdatedBy { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public bool IsDeleted { get; set; }

        public Vehicle? Vehicle { get; set; }
        public Customer? Customer { get; set; }
    }

    /// <summary>One money movement for an imported vehicle: its import (purchase) or its sale.</summary>
    public class VehicleTransaction : IAgencyOwned, IAuditEntity
    {
        public int Id { get; set; }
        public Guid AgencyId { get; set; }
        public int ImportedVehicleId { get; set; }
        public TransactionType Type { get; set; }
        public decimal Amount { get; set; }
        public DateTime OccurredAt { get; set; }

        /// <summary>Set for imports: the Manufacturer service buy request.</summary>
        public int? BuyRequestId { get; set; }

        /// <summary>Set for sales: the buyer.</summary>
        public int? CustomerId { get; set; }

        // Audit properties
        public int? CreatedBy { get; set; }
        public DateTime? CreatedAt { get; set; }
        public int? UpdatedBy { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public bool IsDeleted { get; set; }

        public ImportedVehicle? ImportedVehicle { get; set; }
        public Customer? Customer { get; set; }
    }

    public class Customer : IAgencyOwned, IAuditEntity
    {
        public int Id { get; set; }
        public Guid AgencyId { get; set; }
        public string FullName { get; set; } = string.Empty;
        public string? Email { get; set; }
        public string? PhoneNumber { get; set; }

        // Audit properties
        public int? CreatedBy { get; set; }
        public DateTime? CreatedAt { get; set; }
        public int? UpdatedBy { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public bool IsDeleted { get; set; }
    }
}
