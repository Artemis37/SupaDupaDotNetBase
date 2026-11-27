using System.ComponentModel.DataAnnotations;
using Manufacturer.Domain.Enums;
using Manufacturer.Domain.Repositories;
using Shared.Application.Decorators;
using Shared.Application.Interfaces;
using Shared.Application.Models;
using Shared.Application.Security;
using ValidationAttribute = Shared.Application.Decorators.ValidationAttribute;

namespace Manufacturer.Application.Commands;

/// <summary>Adds one vehicle unit to a variant's available stock. Returns the new vehicle id.</summary>
public class CreateVehicleCommand : ICommand<int>
{
    public int VariantId { get; set; }

    [Required(ErrorMessage = "VIN is required")]
    [RegularExpression(VehicleValidation.VinPattern, ErrorMessage = VehicleValidation.VinErrorMessage)]
    public string Vin { get; set; } = string.Empty;

    [Required(ErrorMessage = "Color is required")]
    [StringLength(50, MinimumLength = 1, ErrorMessage = "Color must be between 1 and 50 characters")]
    public string Color { get; set; } = string.Empty;
}

[Logging]
[Validation]
public class CreateVehicleCommandHandler : ICommandHandler<CreateVehicleCommand, int>
{
    private readonly IVehicleRepository _vehicleRepository;
    private readonly IVehicleVariantRepository _variantRepository;
    private readonly ICurrentUser _currentUser;

    public CreateVehicleCommandHandler(
        IVehicleRepository vehicleRepository,
        IVehicleVariantRepository variantRepository,
        ICurrentUser currentUser)
    {
        _vehicleRepository = vehicleRepository;
        _variantRepository = variantRepository;
        _currentUser = currentUser;
    }

    public async Task<Result<int>> Handle(CreateVehicleCommand command)
    {
        var variant = await _variantRepository.GetByIdAsync(command.VariantId);
        if (variant == null)
        {
            return Result<int>.Fail("Variant not found");
        }

        if (variant.ManufacturerId != _currentUser.TenantId)
        {
            return Result<int>.Fail("Unauthorized to add vehicles to this variant");
        }

        if (await _vehicleRepository.VinExistsAsync(command.Vin))
        {
            return Result<int>.Fail($"A vehicle with VIN {command.Vin} already exists");
        }

        var vehicle = new Domain.Models.Vehicle
        {
            VariantId = variant.Id,
            ManufacturerId = variant.ManufacturerId,
            Vin = command.Vin,
            Color = command.Color.Trim(),
            Status = VehicleStatus.Available
        };

        await _vehicleRepository.AddAsync(vehicle);
        await _vehicleRepository.SaveChangesAsync();

        return Result<int>.Ok(vehicle.Id);
    }
}
