using System.ComponentModel.DataAnnotations;
using Manufacturer.Domain.Enums;
using Manufacturer.Domain.Models;
using Manufacturer.Domain.Repositories;
using Shared.Application.Decorators;
using Shared.Application.Interfaces;
using Shared.Application.Models;
using Shared.Application.Security;
using ValidationAttribute = Shared.Application.Decorators.ValidationAttribute;

namespace Manufacturer.Application.Commands;

/// <summary>Creates a vehicle model for the calling manufacturer. Returns the new model id.</summary>
public class CreateVehicleModelCommand : ICommand<int>
{
    [Required(ErrorMessage = "Name is required")]
    [StringLength(100, MinimumLength = 1, ErrorMessage = "Name must be between 1 and 100 characters")]
    public string Name { get; set; } = string.Empty;

    [EnumDataType(typeof(VehicleType), ErrorMessage = "Type must be Motorcycle or Car")]
    public VehicleType Type { get; set; }
}

[Logging]
[Validation]
public class CreateVehicleModelCommandHandler : ICommandHandler<CreateVehicleModelCommand, int>
{
    private readonly IVehicleModelRepository _modelRepository;
    private readonly IManufacturerRepository _manufacturerRepository;
    private readonly ICurrentUser _currentUser;

    public CreateVehicleModelCommandHandler(
        IVehicleModelRepository modelRepository,
        IManufacturerRepository manufacturerRepository,
        ICurrentUser currentUser)
    {
        _modelRepository = modelRepository;
        _manufacturerRepository = manufacturerRepository;
        _currentUser = currentUser;
    }

    public async Task<Result<int>> Handle(CreateVehicleModelCommand command)
    {
        if (_currentUser.TenantId is not { } manufacturerId)
        {
            return Result<int>.Fail("Manufacturer id is missing from the token");
        }

        if (!await _manufacturerRepository.ExistsAsync(manufacturerId))
        {
            return Result<int>.Fail("Manufacturer profile not found. Create it first");
        }

        var name = command.Name.Trim();
        if (await _modelRepository.NameExistsAsync(manufacturerId, name))
        {
            return Result<int>.Fail($"Model '{name}' already exists");
        }

        var model = new VehicleModel
        {
            ManufacturerId = manufacturerId,
            Name = name,
            Type = command.Type
        };

        await _modelRepository.AddAsync(model);
        await _modelRepository.SaveChangesAsync();

        return Result<int>.Ok(model.Id);
    }
}
