using System.ComponentModel.DataAnnotations;
using Manufacturer.Domain.Repositories;
using Shared.Application.Decorators;
using Shared.Application.Interfaces;
using Shared.Application.Models;
using Shared.Application.Security;
using ValidationAttribute = Shared.Application.Decorators.ValidationAttribute;

namespace Manufacturer.Application.Commands;

/// <summary>Corrects the name or price of one of the calling manufacturer's variants.</summary>
public class UpdateVehicleVariantCommand : ICommand
{
    public int ModelId { get; set; }

    public int Id { get; set; }

    [Required(ErrorMessage = "Name is required")]
    [StringLength(100, MinimumLength = 1, ErrorMessage = "Name must be between 1 and 100 characters")]
    public string Name { get; set; } = string.Empty;

    [Range(typeof(decimal), "0.01", "1000000000", ErrorMessage = "Price must be greater than 0")]
    public decimal Price { get; set; }
}

[Logging]
[Validation]
public class UpdateVehicleVariantCommandHandler : ICommandHandler<UpdateVehicleVariantCommand>
{
    private readonly IVehicleVariantRepository _variantRepository;
    private readonly ICurrentUser _currentUser;

    public UpdateVehicleVariantCommandHandler(IVehicleVariantRepository variantRepository, ICurrentUser currentUser)
    {
        _variantRepository = variantRepository;
        _currentUser = currentUser;
    }

    public async Task<Result> Handle(UpdateVehicleVariantCommand command)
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

        // @BR-platform-ui-006: buy requests keep the unit price they were made with.
        variant.Name = command.Name.Trim();
        variant.Price = command.Price;

        await _variantRepository.UpdateAsync(variant);
        await _variantRepository.SaveChangesAsync();

        return Result.Ok();
    }
}
