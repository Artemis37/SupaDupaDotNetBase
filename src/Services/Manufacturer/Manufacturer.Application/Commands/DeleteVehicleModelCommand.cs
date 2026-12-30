using Manufacturer.Domain.Repositories;
using Shared.Application.Decorators;
using Shared.Application.Interfaces;
using Shared.Application.Models;
using Shared.Application.Security;

namespace Manufacturer.Application.Commands;

/// <summary>Removes (soft deletes) a model that has no variants.</summary>
public class DeleteVehicleModelCommand : ICommand
{
    public int Id { get; set; }
}

[Logging]
public class DeleteVehicleModelCommandHandler : ICommandHandler<DeleteVehicleModelCommand>
{
    private readonly IVehicleModelRepository _modelRepository;
    private readonly ICurrentUser _currentUser;

    public DeleteVehicleModelCommandHandler(IVehicleModelRepository modelRepository, ICurrentUser currentUser)
    {
        _modelRepository = modelRepository;
        _currentUser = currentUser;
    }

    public async Task<Result> Handle(DeleteVehicleModelCommand command)
    {
        var model = await _modelRepository.GetByIdAsync(command.Id);

        if (model == null)
        {
            return Result.Fail("Model not found");
        }

        // @BR-platform-ui-001
        if (model.ManufacturerId != _currentUser.TenantId)
        {
            return Result.Fail("Unauthorized to change this model");
        }

        // @BR-platform-ui-003
        // @ADR-platform-ui-005
        var variants = await _modelRepository.CountVariantsAsync(model.Id);
        if (variants > 0)
        {
            return Result.Fail($"Model has {variants} {(variants == 1 ? "variant" : "variants")} and can't be deleted");
        }

        await _modelRepository.DeleteAsync(model);
        await _modelRepository.SaveChangesAsync();

        return Result.Ok();
    }
}
