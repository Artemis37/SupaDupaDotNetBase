using System.ComponentModel.DataAnnotations;
using Manufacturer.Domain.Repositories;
using Shared.Application.Decorators;
using Shared.Application.Interfaces;
using Shared.Application.Models;
using Shared.Application.Security;
using ValidationAttribute = Shared.Application.Decorators.ValidationAttribute;

namespace Manufacturer.Application.Commands;

/// <summary>Corrects the calling manufacturer's profile.</summary>
public class UpdateManufacturerProfileCommand : ICommand
{
    [Required(ErrorMessage = "Name is required")]
    [StringLength(200, MinimumLength = 2, ErrorMessage = "Name must be between 2 and 200 characters")]
    public string Name { get; set; } = string.Empty;

    [StringLength(100)]
    public string? Country { get; set; }
}

[Logging]
[Validation]
public class UpdateManufacturerProfileCommandHandler : ICommandHandler<UpdateManufacturerProfileCommand>
{
    private readonly IManufacturerRepository _manufacturerRepository;
    private readonly ICurrentUser _currentUser;

    public UpdateManufacturerProfileCommandHandler(IManufacturerRepository manufacturerRepository, ICurrentUser currentUser)
    {
        _manufacturerRepository = manufacturerRepository;
        _currentUser = currentUser;
    }

    public async Task<Result> Handle(UpdateManufacturerProfileCommand command)
    {
        if (_currentUser.TenantId is not { } manufacturerId)
        {
            return Result.Fail("Manufacturer id is missing from the token");
        }

        var manufacturer = await _manufacturerRepository.GetByIdAsync(manufacturerId);
        if (manufacturer == null)
        {
            return Result.Fail("Manufacturer profile not found. Create it first");
        }

        manufacturer.Name = command.Name.Trim();
        manufacturer.Country = command.Country?.Trim();

        await _manufacturerRepository.UpdateAsync(manufacturer);
        await _manufacturerRepository.SaveChangesAsync();

        return Result.Ok();
    }
}
