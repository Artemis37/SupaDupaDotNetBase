using Manufacturer.Domain.Enums;
using Manufacturer.Domain.Repositories;
using Shared.Application.Decorators;
using Shared.Application.Interfaces;
using Shared.Application.Models;
using Shared.Application.Security;

namespace Manufacturer.Application.Commands;

/// <summary>Removes (soft deletes) a vehicle that is still in stock.</summary>
public class DeleteVehicleCommand : ICommand
{
    public int Id { get; set; }
}

[Logging]
public class DeleteVehicleCommandHandler : ICommandHandler<DeleteVehicleCommand>
{
    private readonly IVehicleRepository _vehicleRepository;
    private readonly ICurrentUser _currentUser;

    public DeleteVehicleCommandHandler(IVehicleRepository vehicleRepository, ICurrentUser currentUser)
    {
        _vehicleRepository = vehicleRepository;
        _currentUser = currentUser;
    }

    public async Task<Result> Handle(DeleteVehicleCommand command)
    {
        var vehicle = await _vehicleRepository.GetByIdAsync(command.Id);

        if (vehicle == null)
        {
            return Result.Fail("Vehicle not found");
        }

        // @BR-platform-ui-001
        if (vehicle.ManufacturerId != _currentUser.TenantId)
        {
            return Result.Fail("Unauthorized to delete this vehicle");
        }

        // @BR-platform-ui-010: the new concurrency stamp below also refuses a purchase that happens meanwhile.
        if (vehicle.Status != VehicleStatus.Available)
        {
            return Result.Fail("Sold vehicles cannot be deleted");
        }

        vehicle.IsDeleted = true;
        vehicle.UpdatedBy = _currentUser.AccountId;
        vehicle.UpdatedAt = DateTime.UtcNow;
        vehicle.ConcurrencyStamp = Guid.NewGuid();

        await _vehicleRepository.UpdateAsync(vehicle);
        await _vehicleRepository.SaveChangesAsync();

        return Result.Ok();
    }
}
