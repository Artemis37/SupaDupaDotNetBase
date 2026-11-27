using System.ComponentModel.DataAnnotations;
using Manufacturer.Application.Converters;
using Manufacturer.Application.Dtos;
using Manufacturer.Domain.Enums;
using Manufacturer.Domain.Models;
using Manufacturer.Domain.Repositories;
using Shared.Application.Decorators;
using Shared.Application.Interfaces;
using Shared.Application.Models;
using Shared.Application.Security;
using ValidationAttribute = Shared.Application.Decorators.ValidationAttribute;

namespace Manufacturer.Application.Commands;

/// <summary>
/// An agency buys vehicles, either <see cref="Quantity"/> units of a variant or specific <see cref="VehicleIds"/>.
/// </summary>
public class CreateBuyRequestCommand : ICommand<BuyRequestDto>, IValidatableObject
{
    public const int MaxVehiclesPerRequest = 100;

    /// <summary>Buy by kind: the variant to buy from (requires <see cref="Quantity"/>).</summary>
    public int? VariantId { get; set; }

    [Range(1, MaxVehiclesPerRequest, ErrorMessage = "Quantity must be between 1 and 100")]
    public int? Quantity { get; set; }

    /// <summary>Buy specific vehicles by id.</summary>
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

        if (bySpecificVehicles && VehicleIds!.Distinct().Count() > MaxVehiclesPerRequest)
        {
            yield return new ValidationResult($"At most {MaxVehiclesPerRequest} vehicles can be bought at once", new[] { nameof(VehicleIds) });
        }
    }
}

[Logging]
[Validation]
[Audit]
public class CreateBuyRequestCommandHandler : ICommandHandler<CreateBuyRequestCommand, BuyRequestDto>
{
    private readonly IVehicleRepository _vehicleRepository;
    private readonly IVehicleVariantRepository _variantRepository;
    private readonly IBuyRequestRepository _buyRequestRepository;
    private readonly ICurrentUser _currentUser;

    public CreateBuyRequestCommandHandler(
        IVehicleRepository vehicleRepository,
        IVehicleVariantRepository variantRepository,
        IBuyRequestRepository buyRequestRepository,
        ICurrentUser currentUser)
    {
        _vehicleRepository = vehicleRepository;
        _variantRepository = variantRepository;
        _buyRequestRepository = buyRequestRepository;
        _currentUser = currentUser;
    }

    public async Task<Result<BuyRequestDto>> Handle(CreateBuyRequestCommand command)
    {
        if (_currentUser.TenantId is not { } agencyId)
        {
            return Result<BuyRequestDto>.Fail("Agency id is missing from the token");
        }

        var selection = command.VehicleIds is { Count: > 0 }
            ? await SelectSpecificVehiclesAsync(command.VehicleIds)
            : await SelectByVariantAsync(command.VariantId!.Value, command.Quantity!.Value);

        if (selection.IsFailure)
        {
            return Result<BuyRequestDto>.Fail(selection.Error);
        }

        var vehicles = selection.Value;

        var manufacturerIds = vehicles.Select(v => v.ManufacturerId).Distinct().ToList();
        if (manufacturerIds.Count > 1)
        {
            return Result<BuyRequestDto>.Fail("All vehicles in a buy request must come from the same manufacturer");
        }

        // TODO: let the manufacturer accept/reject requests. Until then a request is accepted as soon as stock is sufficient.
        var now = DateTime.UtcNow;
        var buyRequest = new BuyRequest
        {
            ManufacturerId = manufacturerIds[0],
            AgencyId = agencyId,
            Status = BuyRequestStatus.Accepted,
            RequestedAt = now,
            DecidedAt = now
        };

        foreach (var vehicle in vehicles)
        {
            vehicle.Status = VehicleStatus.Sold;
            vehicle.SoldToAgencyId = agencyId;
            vehicle.SoldAt = now;
            vehicle.ConcurrencyStamp = Guid.NewGuid();

            buyRequest.Items.Add(new BuyRequestItem
            {
                VehicleId = vehicle.Id,
                Vehicle = vehicle,
                UnitPrice = vehicle.Variant!.Price
            });
        }

        buyRequest.TotalAmount = buyRequest.Items.Sum(i => i.UnitPrice);

        // Vehicles and the request are saved in one SaveChanges (one transaction). The vehicles' concurrency
        // stamp makes a concurrent request for the same units fail instead of selling them twice.
        await _buyRequestRepository.AddAsync(buyRequest);
        await _buyRequestRepository.SaveChangesAsync();

        return Result<BuyRequestDto>.Ok(DomainConverter.Map(buyRequest));
    }

    private async Task<Result<List<Domain.Models.Vehicle>>> SelectSpecificVehiclesAsync(List<int> vehicleIds)
    {
        var ids = vehicleIds.Distinct().ToList();
        var vehicles = await _vehicleRepository.GetByIdsWithDetailsAsync(ids);

        var missing = ids.Except(vehicles.Select(v => v.Id)).ToList();
        if (missing.Count > 0)
        {
            return Result<List<Domain.Models.Vehicle>>.Fail($"Vehicles not found: {string.Join(", ", missing)}");
        }

        var unavailable = vehicles.Where(v => v.Status != VehicleStatus.Available).Select(v => v.Id).ToList();
        if (unavailable.Count > 0)
        {
            return Result<List<Domain.Models.Vehicle>>.Fail($"Vehicles not available: {string.Join(", ", unavailable)}");
        }

        return Result<List<Domain.Models.Vehicle>>.Ok(vehicles);
    }

    private async Task<Result<List<Domain.Models.Vehicle>>> SelectByVariantAsync(int variantId, int quantity)
    {
        var variant = await _variantRepository.GetByIdAsync(variantId);
        if (variant == null)
        {
            return Result<List<Domain.Models.Vehicle>>.Fail("Variant not found");
        }

        var vehicles = await _vehicleRepository.GetAvailableByVariantAsync(variantId, quantity);
        if (vehicles.Count < quantity)
        {
            return Result<List<Domain.Models.Vehicle>>.Fail(
                $"Insufficient stock for variant '{variant.Name}': requested {quantity}, available {vehicles.Count}");
        }

        return Result<List<Domain.Models.Vehicle>>.Ok(vehicles);
    }
}
