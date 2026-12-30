using System.ComponentModel.DataAnnotations;
using Manufacturer.Domain.Enums;
using Manufacturer.Domain.Repositories;
using Shared.Application.Decorators;
using Shared.Application.Interfaces;
using Shared.Application.Models;
using Shared.Application.Security;
using ValidationAttribute = Shared.Application.Decorators.ValidationAttribute;

namespace Manufacturer.Application.Commands;

/// <summary>Corrects the VIN/color of a vehicle that is still in stock.</summary>
public class UpdateVehicleCommand : ICommand
{
    public int Id { get; set; }

    [Required(ErrorMessage = "VIN is required")]
    [RegularExpression(VehicleValidation.VinPattern, ErrorMessage = VehicleValidation.VinErrorMessage)]
    public string Vin { get; set; } = string.Empty;

    [Required(ErrorMessage = "Color is required")]
    [StringLength(50, MinimumLength = 1, ErrorMessage = "Color must be between 1 and 50 characters")]
    public string Color { get; set; } = string.Empty;
}

[Logging]
[Validation]
public class UpdateVehicleCommandHandler : ICommandHandler<UpdateVehicleCommand>
{
    private readonly IVehicleRepository _vehicleRepository;
    private readonly ICurrentUser _currentUser;

    public UpdateVehicleCommandHandler(IVehicleRepository vehicleRepository, ICurrentUser currentUser)
    {
        _vehicleRepository = vehicleRepository;
        _currentUser = currentUser;
    }

    public async Task<Result> Handle(UpdateVehicleCommand command)
    {
        var vehicle = await _vehicleRepository.GetByIdAsync(command.Id);

        if (vehicle == null)
        {
            return Result.Fail("Vehicle not found");
        }

        // @BR-platform-ui-001
        if (vehicle.ManufacturerId != _currentUser.TenantId)
        {
            return Result.Fail("Unauthorized to update this vehicle");
        }

        // @BR-platform-ui-010: the new concurrency stamp below also refuses a purchase that happens meanwhile.
        if (vehicle.Status != VehicleStatus.Available)
        {
            return Result.Fail("Sold vehicles cannot be changed");
        }

        if (!string.Equals(vehicle.Vin, command.Vin, StringComparison.Ordinal) &&
            await _vehicleRepository.VinExistsAsync(command.Vin))
        {
            return Result.Fail($"A vehicle with VIN {command.Vin} already exists");
        }

        vehicle.Vin = command.Vin;
        vehicle.Color = command.Color.Trim();
        vehicle.UpdatedBy = _currentUser.AccountId;
        vehicle.UpdatedAt = DateTime.UtcNow;
        vehicle.ConcurrencyStamp = Guid.NewGuid();

        await _vehicleRepository.UpdateAsync(vehicle);
        await _vehicleRepository.SaveChangesAsync();

        return Result.Ok();
    }
}
