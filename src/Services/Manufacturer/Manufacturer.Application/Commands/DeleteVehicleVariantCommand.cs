using Manufacturer.Domain.Repositories;
using Shared.Application.Decorators;
using Shared.Application.Interfaces;
using Shared.Application.Models;
using Shared.Application.Security;

namespace Manufacturer.Application.Commands;

/// <summary>Removes (soft deletes) a variant that has no vehicles.</summary>
public class DeleteVehicleVariantCommand : ICommand
{
    public int ModelId { get; set; }

    public int Id { get; set; }
}

[Logging]
public class DeleteVehicleVariantCommandHandler : ICommandHandler<DeleteVehicleVariantCommand>
{
    private readonly IVehicleVariantRepository _variantRepository;
    private readonly ICurrentUser _currentUser;

    public DeleteVehicleVariantCommandHandler(IVehicleVariantRepository variantRepository, ICurrentUser currentUser)
    {
        _variantRepository = variantRepository;
        _currentUser = currentUser;
    }

    public async Task<Result> Handle(DeleteVehicleVariantCommand command)
    {
        var variant = await _variantRepository.GetByIdAsync(command.Id);

        if (variant == null || variant.ModelId != command.ModelId)
        {
            return Result.Fail("Variant not found");
        }

        // @BR-platform-ui-001
        if (variant.ManufacturerId != _currentUser.TenantId)
        {
            return Result.Fail("Unauthorized to change this model");
        }

        // Sold vehicles count too.
        // @BR-platform-ui-004
        // @ADR-platform-ui-005
        var vehicles = await _variantRepository.CountVehiclesAsync(variant.Id);
        if (vehicles > 0)
        {
            return Result.Fail($"Variant has {vehicles} {(vehicles == 1 ? "vehicle" : "vehicles")} and can't be deleted");
        }

        await _variantRepository.DeleteAsync(variant);
        await _variantRepository.SaveChangesAsync();

        return Result.Ok();
    }
}
