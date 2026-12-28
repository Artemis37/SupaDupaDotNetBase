using System.ComponentModel.DataAnnotations;
using Manufacturer.Domain.Enums;
using Manufacturer.Domain.Models;
using Manufacturer.Domain.Repositories;
using Shared.Application.Decorators;
using Shared.Application.Interfaces;
using Shared.Application.Models;
using ValidationAttribute = Shared.Application.Decorators.ValidationAttribute;

namespace Manufacturer.Application.Commands;

/// <summary>
/// Adds random vehicles to the "Mock Motors" manufacturer (created on first use). Returns how many were added.
/// </summary>
public class CreateMockVehiclesCommand : ICommand<int>
{
    [Range(1, 10_000, ErrorMessage = "Count must be between 1 and 10000")]
    public int Count { get; set; }
}

[Logging]
[Validation]
public class CreateMockVehiclesCommandHandler : ICommandHandler<CreateMockVehiclesCommand, int>
{
    private static readonly Guid MockManufacturerId = new("00000000-0000-0000-0000-00000000c0de");
    private static readonly string[] Colors = { "Black", "White", "Red", "Blue", "Silver" };

    private readonly IManufacturerRepository _manufacturerRepository;
    private readonly IVehicleModelRepository _modelRepository;
    private readonly IVehicleRepository _vehicleRepository;

    public CreateMockVehiclesCommandHandler(
        IManufacturerRepository manufacturerRepository,
        IVehicleModelRepository modelRepository,
        IVehicleRepository vehicleRepository)
    {
        _manufacturerRepository = manufacturerRepository;
        _modelRepository = modelRepository;
        _vehicleRepository = vehicleRepository;
    }

    public async Task<Result<int>> Handle(CreateMockVehiclesCommand command)
    {
        if (!await _manufacturerRepository.ExistsAsync(MockManufacturerId))
        {
            await _manufacturerRepository.AddAsync(CreateMockManufacturer());
            await _manufacturerRepository.SaveChangesAsync();
        }

        var models = await _modelRepository.GetByManufacturerAsync(MockManufacturerId);
        var variantIds = models.SelectMany(m => m.Variants).Select(v => v.Id).ToList();

        for (int i = 0; i < command.Count; i++)
        {
            await _vehicleRepository.AddAsync(new Vehicle
            {
                VariantId = variantIds[i % variantIds.Count],
                ManufacturerId = MockManufacturerId,
                Vin = "MCK" + Guid.NewGuid().ToString("N")[..14].ToUpperInvariant(),
                Color = Colors[Random.Shared.Next(Colors.Length)]
            });
        }

        await _vehicleRepository.SaveChangesAsync();

        return Result<int>.Ok(command.Count);
    }

    private static ManufacturerProfile CreateMockManufacturer() => new()
    {
        Id = MockManufacturerId,
        Name = "Mock Motors",
        Country = "JP",
        Models =
        {
            CreateModel("Mock Sedan", VehicleType.Car, 25_000m),
            CreateModel("Mock Scooter", VehicleType.Motorcycle, 2_500m)
        }
    };

    private static VehicleModel CreateModel(string name, VehicleType type, decimal price) => new()
    {
        ManufacturerId = MockManufacturerId,
        Name = name,
        Type = type,
        Variants =
        {
            new VehicleVariant { ManufacturerId = MockManufacturerId, Name = "Base", Price = price },
            new VehicleVariant { ManufacturerId = MockManufacturerId, Name = "Sport", Price = price * 1.2m }
        }
    };
}
