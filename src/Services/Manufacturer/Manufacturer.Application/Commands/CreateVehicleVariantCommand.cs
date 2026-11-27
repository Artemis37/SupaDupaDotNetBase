using System.ComponentModel.DataAnnotations;
using Manufacturer.Domain.Models;
using Manufacturer.Domain.Repositories;
using Shared.Application.Decorators;
using Shared.Application.Interfaces;
using Shared.Application.Models;
using Shared.Application.Security;
using ValidationAttribute = Shared.Application.Decorators.ValidationAttribute;

namespace Manufacturer.Application.Commands;

/// <summary>Adds a variant (kind) to one of the calling manufacturer's models. Returns the new variant id.</summary>
public class CreateVehicleVariantCommand : ICommand<int>
{
    public int ModelId { get; set; }

    [Required(ErrorMessage = "Name is required")]
    [StringLength(100, MinimumLength = 1, ErrorMessage = "Name must be between 1 and 100 characters")]
    public string Name { get; set; } = string.Empty;

    [Range(typeof(decimal), "0.01", "1000000000", ErrorMessage = "Price must be greater than 0")]
    public decimal Price { get; set; }
}

[Logging]
[Validation]
public class CreateVehicleVariantCommandHandler : ICommandHandler<CreateVehicleVariantCommand, int>
{
    private readonly IVehicleModelRepository _modelRepository;
    private readonly IVehicleVariantRepository _variantRepository;
    private readonly ICurrentUser _currentUser;

    public CreateVehicleVariantCommandHandler(
        IVehicleModelRepository modelRepository,
        IVehicleVariantRepository variantRepository,
        ICurrentUser currentUser)
    {
        _modelRepository = modelRepository;
        _variantRepository = variantRepository;
        _currentUser = currentUser;
    }

    public async Task<Result<int>> Handle(CreateVehicleVariantCommand command)
    {
        var model = await _modelRepository.GetByIdAsync(command.ModelId);
        if (model == null)
        {
            return Result<int>.Fail("Model not found");
        }

        if (model.ManufacturerId != _currentUser.TenantId)
        {
            return Result<int>.Fail("Unauthorized to add variants to this model");
        }

        var variant = new VehicleVariant
        {
            ModelId = model.Id,
            ManufacturerId = model.ManufacturerId,
            Name = command.Name.Trim(),
            Price = command.Price
        };

        await _variantRepository.AddAsync(variant);
        await _variantRepository.SaveChangesAsync();

        return Result<int>.Ok(variant.Id);
    }
}
