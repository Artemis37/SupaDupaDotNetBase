using System.ComponentModel.DataAnnotations;
using Manufacturer.Domain.Enums;
using Manufacturer.Domain.Repositories;
using Shared.Application.Decorators;
using Shared.Application.Interfaces;
using Shared.Application.Models;
using Shared.Application.Security;
using ValidationAttribute = Shared.Application.Decorators.ValidationAttribute;

namespace Manufacturer.Application.Commands;

/// <summary>Renames or retypes one of the calling manufacturer's models.</summary>
public class UpdateVehicleModelCommand : ICommand
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Name is required")]
    [StringLength(100, MinimumLength = 1, ErrorMessage = "Name must be between 1 and 100 characters")]
    public string Name { get; set; } = string.Empty;

    [EnumDataType(typeof(VehicleType), ErrorMessage = "Type must be Motorcycle or Car")]
    public VehicleType Type { get; set; }
}

[Logging]
[Validation]
public class UpdateVehicleModelCommandHandler : ICommandHandler<UpdateVehicleModelCommand>
{
    private readonly IVehicleModelRepository _modelRepository;
    private readonly ICurrentUser _currentUser;

    public UpdateVehicleModelCommandHandler(IVehicleModelRepository modelRepository, ICurrentUser currentUser)
    {
        _modelRepository = modelRepository;
        _currentUser = currentUser;
    }

    public async Task<Result> Handle(UpdateVehicleModelCommand command)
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

        // @BR-platform-ui-005
        var name = command.Name.Trim();
        if (await _modelRepository.NameExistsAsync(model.ManufacturerId, name, model.Id))
        {
            return Result.Fail($"Model '{name}' already exists");
        }

        model.Name = name;
        model.Type = command.Type;

        await _modelRepository.UpdateAsync(model);
        await _modelRepository.SaveChangesAsync();

        return Result.Ok();
    }
}
