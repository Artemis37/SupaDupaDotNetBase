using Agency.Application.Dtos;
using Agency.Domain.Models;

namespace Agency.Application.Converters;

public static class DomainConverter
{
    public static AgencyDto Map(AgencyProfile agency)
    {
        return new AgencyDto
        {
            Id = agency.Id,
            Name = agency.Name,
            Address = agency.Address,
            CreatedAt = agency.CreatedAt
        };
    }

    /// <summary>Requires Vehicle.Variant.Model to be loaded.</summary>
    public static InventoryItemDto Map(ImportedVehicle importedVehicle)
    {
        var vehicle = importedVehicle.Vehicle;
        var variant = vehicle?.Variant;
        var model = variant?.Model;

        return new InventoryItemDto
        {
            Id = importedVehicle.Id,
            VehicleId = importedVehicle.VehicleId,
            Vin = vehicle?.Vin ?? string.Empty,
            Color = vehicle?.Color ?? string.Empty,
            ManufacturerId = model?.ManufacturerId ?? Guid.Empty,
            ManufacturerName = model?.ManufacturerName ?? string.Empty,
            ModelId = model?.Id ?? 0,
            ModelName = model?.Name ?? string.Empty,
            Type = model?.Type ?? default,
            VariantId = variant?.Id ?? 0,
            VariantName = variant?.Name ?? string.Empty,
            BuyRequestId = importedVehicle.BuyRequestId,
            PurchasePrice = importedVehicle.PurchasePrice,
            SalePrice = importedVehicle.SalePrice,
            Status = importedVehicle.Status,
            ImportedAt = importedVehicle.ImportedAt,
            SoldAt = importedVehicle.SoldAt,
            CustomerId = importedVehicle.CustomerId
        };
    }

    public static CustomerDto Map(Customer customer)
    {
        return new CustomerDto
        {
            Id = customer.Id,
            FullName = customer.FullName,
            Email = customer.Email,
            PhoneNumber = customer.PhoneNumber,
            CreatedAt = customer.CreatedAt
        };
    }

    /// <summary>Requires ImportedVehicle.Vehicle and Customer to be loaded.</summary>
    public static TransactionDto Map(VehicleTransaction transaction)
    {
        return new TransactionDto
        {
            Id = transaction.Id,
            Type = transaction.Type,
            Amount = transaction.Amount,
            OccurredAt = transaction.OccurredAt,
            ImportedVehicleId = transaction.ImportedVehicleId,
            Vin = transaction.ImportedVehicle?.Vehicle?.Vin ?? string.Empty,
            BuyRequestId = transaction.BuyRequestId,
            CustomerId = transaction.CustomerId,
            CustomerName = transaction.Customer?.FullName
        };
    }
}
