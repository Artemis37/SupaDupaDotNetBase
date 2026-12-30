using System.ComponentModel.DataAnnotations;
using Agency.Domain.Enums;

namespace Agency.Application.Dtos
{
    public class AgencyDto
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Address { get; set; }
        public DateTime? CreatedAt { get; set; }
    }

    public class InventoryItemDto
    {
        public int Id { get; set; }
        public int VehicleId { get; set; }
        public string Vin { get; set; } = string.Empty;
        public string Color { get; set; } = string.Empty;
        public Guid ManufacturerId { get; set; }
        public string ManufacturerName { get; set; } = string.Empty;
        public int ModelId { get; set; }
        public string ModelName { get; set; } = string.Empty;
        public VehicleType Type { get; set; }
        public int VariantId { get; set; }
        public string VariantName { get; set; } = string.Empty;
        public int BuyRequestId { get; set; }
        public decimal PurchasePrice { get; set; }
        public decimal? SalePrice { get; set; }
        public ImportedVehicleStatus Status { get; set; }
        public DateTime ImportedAt { get; set; }
        public DateTime? SoldAt { get; set; }
        public int? CustomerId { get; set; }
    }

    public class ImportResultDto
    {
        public int BuyRequestId { get; set; }
        public Guid ManufacturerId { get; set; }
        public string ManufacturerName { get; set; } = string.Empty;
        public decimal TotalAmount { get; set; }
        public List<InventoryItemDto> Vehicles { get; set; } = new();
    }

    public class CustomerDto
    {
        public int Id { get; set; }
        public string FullName { get; set; } = string.Empty;
        public string? Email { get; set; }
        public string? PhoneNumber { get; set; }
        public DateTime? CreatedAt { get; set; }
    }

    public class UpdateCustomerRequest
    {
        // @BR-platform-ui-007
        [Required(ErrorMessage = "FullName is required")]
        [StringLength(200, MinimumLength = 2, ErrorMessage = "FullName must be between 2 and 200 characters")]
        public string FullName { get; set; } = string.Empty;

        [EmailAddress(ErrorMessage = "Email is not valid")]
        [StringLength(254)]
        public string? Email { get; set; }

        [Phone(ErrorMessage = "PhoneNumber is not valid")]
        [StringLength(30)]
        public string? PhoneNumber { get; set; }
    }

    public class TransactionDto
    {
        public int Id { get; set; }
        public TransactionType Type { get; set; }
        public decimal Amount { get; set; }
        public DateTime OccurredAt { get; set; }
        public int ImportedVehicleId { get; set; }
        public string Vin { get; set; } = string.Empty;
        public int? BuyRequestId { get; set; }
        public int? CustomerId { get; set; }
        public string? CustomerName { get; set; }
    }

    public class ReserveVehicleRequest
    {
        /// <summary>Id of the order in the Sales service.</summary>
        public int OrderId { get; set; }
    }

    public class SellVehicleRequest
    {
        public int CustomerId { get; set; }

        [Range(typeof(decimal), "0.01", "1000000000", ErrorMessage = "SalePrice must be greater than 0")]
        public decimal SalePrice { get; set; }

        /// <summary>The order that reserved the vehicle. Leave out to sell a vehicle that is in stock.</summary>
        public int? OrderId { get; set; }
    }
}
