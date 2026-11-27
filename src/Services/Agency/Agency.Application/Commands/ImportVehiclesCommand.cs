using System.ComponentModel.DataAnnotations;
using Agency.Application.Converters;
using Agency.Application.Dtos;
using Agency.Application.Ports;
using Agency.Domain.Enums;
using Agency.Domain.Models;
using Agency.Domain.Repositories;
using Microsoft.Extensions.Logging;
using Shared.Application.Decorators;
using Shared.Application.Interfaces;
using Shared.Application.Models;
using Shared.Application.Security;
using ValidationAttribute = Shared.Application.Decorators.ValidationAttribute;

namespace Agency.Application.Commands;

/// <summary>
/// Imports vehicles from a manufacturer: sends a buy request to the Manufacturer service
/// (by variant + quantity, or specific vehicle ids) and adds the bought vehicles to the agency's stock.
/// </summary>
public class ImportVehiclesCommand : ICommand<ImportResultDto>, IValidatableObject
{
    public const int MaxVehiclesPerImport = 100;

    public int? VariantId { get; set; }

    [Range(1, MaxVehiclesPerImport, ErrorMessage = "Quantity must be between 1 and 100")]
    public int? Quantity { get; set; }

    public List<int>? VehicleIds { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var bySpecificVehicles = VehicleIds is { Count: > 0 };
        var byVariant = VariantId.HasValue || Quantity.HasValue;

        if (bySpecificVehicles == byVariant)
        {
            yield return new ValidationResult(
                "Provide either variantId with quantity, or vehicleIds",
                new[] { nameof(VariantId), nameof(VehicleIds) });
            yield break;
        }

        if (byVariant && (!VariantId.HasValue || !Quantity.HasValue))
        {
            yield return new ValidationResult("variantId and quantity must be provided together", new[] { nameof(VariantId), nameof(Quantity) });
        }

        if (bySpecificVehicles && VehicleIds!.Distinct().Count() > MaxVehiclesPerImport)
        {
            yield return new ValidationResult($"At most {MaxVehiclesPerImport} vehicles can be imported at once", new[] { nameof(VehicleIds) });
        }
    }
}

[Logging]
[Validation]
[Audit]
public class ImportVehiclesCommandHandler : ICommandHandler<ImportVehiclesCommand, ImportResultDto>
{
    private readonly IManufacturerClient _manufacturerClient;
    private readonly IAgencyRepository _agencyRepository;
    private readonly IVehicleCatalogRepository _catalogRepository;
    private readonly IImportedVehicleRepository _importedVehicleRepository;
    private readonly IVehicleTransactionRepository _transactionRepository;
    private readonly ICurrentUser _currentUser;
    private readonly ILogger<ImportVehiclesCommandHandler> _logger;

    public ImportVehiclesCommandHandler(
        IManufacturerClient manufacturerClient,
        IAgencyRepository agencyRepository,
        IVehicleCatalogRepository catalogRepository,
        IImportedVehicleRepository importedVehicleRepository,
        IVehicleTransactionRepository transactionRepository,
        ICurrentUser currentUser,
        ILogger<ImportVehiclesCommandHandler> logger)
    {
        _manufacturerClient = manufacturerClient;
        _agencyRepository = agencyRepository;
        _catalogRepository = catalogRepository;
        _importedVehicleRepository = importedVehicleRepository;
        _transactionRepository = transactionRepository;
        _currentUser = currentUser;
        _logger = logger;
    }

    public async Task<Result<ImportResultDto>> Handle(ImportVehiclesCommand command)
    {
        if (_currentUser.TenantId is not { } agencyId)
        {
            return Result<ImportResultDto>.Fail("Agency id is missing from the token");
        }

        if (!await _agencyRepository.ExistsAsync(agencyId))
        {
            return Result<ImportResultDto>.Fail("Agency profile not found. Create it first");
        }

        var buyResult = await _manufacturerClient.CreateBuyRequestAsync(new ManufacturerBuyRequest
        {
            VariantId = command.VehicleIds is { Count: > 0 } ? null : command.VariantId,
            Quantity = command.VehicleIds is { Count: > 0 } ? null : command.Quantity,
            VehicleIds = command.VehicleIds is { Count: > 0 } ? command.VehicleIds.Distinct().ToList() : null
        });

        if (buyResult.IsFailure)
        {
            return Result<ImportResultDto>.Fail(buyResult.Error);
        }

        var purchase = buyResult.Value;
        var now = DateTime.UtcNow;

        await _catalogRepository.UpsertAsync(
            BuildModelCopies(purchase, now),
            BuildVariantCopies(purchase, now),
            BuildVehicleCopies(purchase, now));

        var importedVehicles = new List<ImportedVehicle>();
        foreach (var vehicle in purchase.Vehicles)
        {
            var importedVehicle = new ImportedVehicle
            {
                AgencyId = agencyId,
                VehicleId = vehicle.VehicleId,
                BuyRequestId = purchase.Id,
                PurchasePrice = vehicle.UnitPrice,
                Status = ImportedVehicleStatus.InStock,
                ImportedAt = now
            };
            importedVehicles.Add(importedVehicle);

            await _importedVehicleRepository.AddAsync(importedVehicle);
            await _transactionRepository.AddAsync(new VehicleTransaction
            {
                AgencyId = agencyId,
                ImportedVehicle = importedVehicle,
                Type = TransactionType.Import,
                Amount = vehicle.UnitPrice,
                BuyRequestId = purchase.Id,
                OccurredAt = now
            });
        }

        try
        {
            await _importedVehicleRepository.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            // The manufacturer already marked the vehicles as sold to this agency.
            // TODO: retry with an outbox / compensating action so the purchase is never lost.
            _logger.LogCritical(ex,
                "Buy request {BuyRequestId} was accepted by the Manufacturer service but saving the import for agency {AgencyId} failed",
                purchase.Id, agencyId);
            throw;
        }

        var saved = await _importedVehicleRepository.GetByIdsWithDetailsAsync(importedVehicles.Select(v => v.Id).ToList());

        return Result<ImportResultDto>.Ok(new ImportResultDto
        {
            BuyRequestId = purchase.Id,
            ManufacturerId = purchase.ManufacturerId,
            ManufacturerName = purchase.ManufacturerName,
            TotalAmount = purchase.TotalAmount,
            Vehicles = saved.Select(DomainConverter.Map).ToList()
        });
    }

    private static List<VehicleModel> BuildModelCopies(ManufacturerBuyResponse purchase, DateTime now)
    {
        return purchase.Vehicles
            .GroupBy(v => v.ModelId)
            .Select(g => new VehicleModel
            {
                Id = g.Key,
                ManufacturerId = purchase.ManufacturerId,
                ManufacturerName = purchase.ManufacturerName,
                Name = g.First().ModelName,
                Type = g.First().Type,
                SyncedAt = now
            })
            .ToList();
    }

    private static List<VehicleVariant> BuildVariantCopies(ManufacturerBuyResponse purchase, DateTime now)
    {
        return purchase.Vehicles
            .GroupBy(v => v.VariantId)
            .Select(g => new VehicleVariant
            {
                Id = g.Key,
                ModelId = g.First().ModelId,
                Name = g.First().VariantName,
                ManufacturerPrice = g.First().UnitPrice,
                SyncedAt = now
            })
            .ToList();
    }

    private static List<Vehicle> BuildVehicleCopies(ManufacturerBuyResponse purchase, DateTime now)
    {
        return purchase.Vehicles
            .Select(v => new Vehicle
            {
                Id = v.VehicleId,
                VariantId = v.VariantId,
                Vin = v.Vin,
                Color = v.Color,
                SyncedAt = now
            })
            .ToList();
    }
}
