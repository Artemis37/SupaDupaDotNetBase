using System.ComponentModel.DataAnnotations;
using Manufacturer.Domain.Enums;

namespace Manufacturer.Application.Dtos
{
    public class ManufacturerDto
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Country { get; set; }
        public DateTime? CreatedAt { get; set; }
    }

    public class VehicleModelDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public VehicleType Type { get; set; }
        public List<VehicleVariantDto> Variants { get; set; } = new();
    }

    public class VehicleVariantDto
    {
        public int Id { get; set; }
        public int ModelId { get; set; }
        public string Name { get; set; } = string.Empty;
        public decimal Price { get; set; }
        public int AvailableCount { get; set; }
    }

    public class VehicleDto
    {
        public int Id { get; set; }
        public int VariantId { get; set; }
        public string VariantName { get; set; } = string.Empty;
        public int ModelId { get; set; }
        public string ModelName { get; set; } = string.Empty;
        public VehicleType Type { get; set; }
        public string Vin { get; set; } = string.Empty;
        public string Color { get; set; } = string.Empty;
        public VehicleStatus Status { get; set; }
        public Guid? SoldToAgencyId { get; set; }
        public DateTime? SoldAt { get; set; }
        public DateTime? CreatedAt { get; set; }
    }

    /// <summary>One vehicle as copied by the Sync service.</summary>
    public class VehicleFeedItemDto
    {
        public int Id { get; set; }
        public Guid ManufacturerId { get; set; }
        public string ManufacturerName { get; set; } = string.Empty;
        public string ModelName { get; set; } = string.Empty;
        public int VariantId { get; set; }
        public string VariantName { get; set; } = string.Empty;
        public decimal Price { get; set; }
        public string Vin { get; set; } = string.Empty;
        public string Color { get; set; } = string.Empty;
        public VehicleStatus Status { get; set; }
    }

    public class CatalogItemDto
    {
        public Guid ManufacturerId { get; set; }
        public string ManufacturerName { get; set; } = string.Empty;
        public int ModelId { get; set; }
        public string ModelName { get; set; } = string.Empty;
        public VehicleType Type { get; set; }
        public int VariantId { get; set; }
        public string VariantName { get; set; } = string.Empty;
        public decimal Price { get; set; }
        public int AvailableCount { get; set; }
    }

    public class BuyRequestDto
    {
        public int Id { get; set; }
        public Guid ManufacturerId { get; set; }
        public string ManufacturerName { get; set; } = string.Empty;
        public Guid AgencyId { get; set; }
        public BuyRequestStatus Status { get; set; }
        public decimal TotalAmount { get; set; }
        public DateTime RequestedAt { get; set; }
        public List<BuyRequestVehicleDto> Vehicles { get; set; } = new();
    }

    public class BuyRequestVehicleDto
    {
        public int VehicleId { get; set; }
        public string Vin { get; set; } = string.Empty;
        public string Color { get; set; } = string.Empty;
        public decimal UnitPrice { get; set; }
        public int VariantId { get; set; }
        public string VariantName { get; set; } = string.Empty;
        public int ModelId { get; set; }
        public string ModelName { get; set; } = string.Empty;
        public VehicleType Type { get; set; }
    }

    public class CreateVehicleVariantRequest
    {
        [Required(ErrorMessage = "Name is required")]
        [StringLength(100, MinimumLength = 1)]
        public string Name { get; set; } = string.Empty;

        [Range(typeof(decimal), "0.01", "1000000000", ErrorMessage = "Price must be greater than 0")]
        public decimal Price { get; set; }
    }

    public class UpdateVehicleModelRequest
    {
        [Required(ErrorMessage = "Name is required")]
        [StringLength(100, MinimumLength = 1)]
        public string Name { get; set; } = string.Empty;

        /// <summary>Required, so that leaving it out can't turn a car into the default type.</summary>
        [Required(ErrorMessage = "Type is required")]
        public VehicleType? Type { get; set; }
    }

    public class UpdateVehicleVariantRequest
    {
        [Required(ErrorMessage = "Name is required")]
        [StringLength(100, MinimumLength = 1)]
        public string Name { get; set; } = string.Empty;

        [Range(typeof(decimal), "0.01", "1000000000", ErrorMessage = "Price must be greater than 0")]
        public decimal Price { get; set; }
    }

    public class UpdateVehicleRequest
    {
        [Required(ErrorMessage = "VIN is required")]
        public string Vin { get; set; } = string.Empty;

        [Required(ErrorMessage = "Color is required")]
        public string Color { get; set; } = string.Empty;
    }
}
