using Manufacturer.Application.Dtos;
using Manufacturer.Domain.Models;
using Manufacturer.Domain.ReadModels;

namespace Manufacturer.Application.Converters;

public static class DomainConverter
{
    public static ManufacturerDto Map(ManufacturerProfile manufacturer)
    {
        return new ManufacturerDto
        {
            Id = manufacturer.Id,
            Name = manufacturer.Name,
            Country = manufacturer.Country,
            CreatedAt = manufacturer.CreatedAt
        };
    }

    public static VehicleModelDto Map(VehicleModel model, IReadOnlyDictionary<int, int> availableCounts)
    {
        return new VehicleModelDto
        {
            Id = model.Id,
            Name = model.Name,
            Type = model.Type,
            Variants = model.Variants
                .OrderBy(v => v.Id)
                .Select(v => new VehicleVariantDto
                {
                    Id = v.Id,
                    ModelId = v.ModelId,
                    Name = v.Name,
                    Price = v.Price,
                    AvailableCount = availableCounts.GetValueOrDefault(v.Id)
                })
                .ToList()
        };
    }

    public static VehicleDto Map(Vehicle vehicle)
    {
        return new VehicleDto
        {
            Id = vehicle.Id,
            VariantId = vehicle.VariantId,
            VariantName = vehicle.Variant?.Name ?? string.Empty,
            ModelId = vehicle.Variant?.ModelId ?? 0,
            ModelName = vehicle.Variant?.Model?.Name ?? string.Empty,
            Type = vehicle.Variant?.Model?.Type ?? default,
            Vin = vehicle.Vin,
            Color = vehicle.Color,
            Status = vehicle.Status,
            SoldToAgencyId = vehicle.SoldToAgencyId,
            SoldAt = vehicle.SoldAt,
            CreatedAt = vehicle.CreatedAt
        };
    }

    public static List<VehicleDto> Map(IEnumerable<Vehicle> vehicles)
    {
        return vehicles.Select(Map).ToList();
    }

    public static CatalogItemDto Map(CatalogEntry entry)
    {
        return new CatalogItemDto
        {
            ManufacturerId = entry.ManufacturerId,
            ManufacturerName = entry.ManufacturerName,
            ModelId = entry.ModelId,
            ModelName = entry.ModelName,
            Type = entry.Type,
            VariantId = entry.VariantId,
            VariantName = entry.VariantName,
            Price = entry.Price,
            AvailableCount = entry.AvailableCount
        };
    }

    /// <summary>Requires Items.Vehicle.Variant.Model (and optionally Manufacturer) to be loaded.</summary>
    public static BuyRequestDto Map(BuyRequest buyRequest)
    {
        return new BuyRequestDto
        {
            Id = buyRequest.Id,
            ManufacturerId = buyRequest.ManufacturerId,
            ManufacturerName = buyRequest.Manufacturer?.Name
                ?? buyRequest.Items.Select(i => i.Vehicle?.Variant?.Model?.Manufacturer?.Name).FirstOrDefault(n => n != null)
                ?? string.Empty,
            AgencyId = buyRequest.AgencyId,
            Status = buyRequest.Status,
            TotalAmount = buyRequest.TotalAmount,
            RequestedAt = buyRequest.RequestedAt,
            Vehicles = buyRequest.Items
                .OrderBy(i => i.VehicleId)
                .Select(i => new BuyRequestVehicleDto
                {
                    VehicleId = i.VehicleId,
                    Vin = i.Vehicle?.Vin ?? string.Empty,
                    Color = i.Vehicle?.Color ?? string.Empty,
                    UnitPrice = i.UnitPrice,
                    VariantId = i.Vehicle?.VariantId ?? 0,
                    VariantName = i.Vehicle?.Variant?.Name ?? string.Empty,
                    ModelId = i.Vehicle?.Variant?.ModelId ?? 0,
                    ModelName = i.Vehicle?.Variant?.Model?.Name ?? string.Empty,
                    Type = i.Vehicle?.Variant?.Model?.Type ?? default
                })
                .ToList()
        };
    }
}
