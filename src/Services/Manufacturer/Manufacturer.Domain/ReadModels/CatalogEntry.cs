using Manufacturer.Domain.Enums;

namespace Manufacturer.Domain.ReadModels;

/// <summary>A variant that currently has vehicles available for export.</summary>
public class CatalogEntry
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
