using Agency.Domain.Enums;
using Agency.Domain.Repositories;
using Shared.Application.Decorators;
using Shared.Application.Interfaces;
using Shared.Application.Models;

namespace Agency.Application.Commands;

/// <summary>Holds an in-stock vehicle for an order of the Sales service.</summary>
public class ReserveVehicleCommand : ICommand
{
    public int ImportedVehicleId { get; set; }
    public int OrderId { get; set; }
}

[Logging]
[Audit]
public class ReserveVehicleCommandHandler : ICommandHandler<ReserveVehicleCommand>
{
    private readonly IImportedVehicleRepository _importedVehicleRepository;

    public ReserveVehicleCommandHandler(IImportedVehicleRepository importedVehicleRepository)
    {
        _importedVehicleRepository = importedVehicleRepository;
    }

    public async Task<Result> Handle(ReserveVehicleCommand command)
    {
        var importedVehicle = await _importedVehicleRepository.GetByIdAsync(command.ImportedVehicleId);
        if (importedVehicle == null)
        {
            return Result.Fail("Vehicle not found in inventory");
        }

        if (importedVehicle.Status != ImportedVehicleStatus.InStock)
        {
            return Result.Fail("Vehicle is not in stock");
        }

        importedVehicle.Status = ImportedVehicleStatus.Reserved;
        importedVehicle.ReservedByOrderId = command.OrderId;
        importedVehicle.ConcurrencyStamp = Guid.NewGuid();

        await _importedVehicleRepository.SaveChangesAsync();

        return Result.Ok();
    }
}
