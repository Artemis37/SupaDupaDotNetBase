using System.ComponentModel.DataAnnotations;
using Manufacturer.Domain.Models;
using Manufacturer.Domain.Repositories;
using Shared.Application.Decorators;
using Shared.Application.Interfaces;
using Shared.Application.Models;
using Shared.Application.Security;
using ValidationAttribute = Shared.Application.Decorators.ValidationAttribute;

namespace Manufacturer.Application.Commands;

/// <summary>Creates the manufacturer profile for the calling manufacturer account (one per account).</summary>
public class CreateManufacturerProfileCommand : ICommand
{
    [Required(ErrorMessage = "Name is required")]
    [StringLength(200, MinimumLength = 2, ErrorMessage = "Name must be between 2 and 200 characters")]
    public string Name { get; set; } = string.Empty;

    [StringLength(100)]
    public string? Country { get; set; }
}

[Logging]
[Validation]
public class CreateManufacturerProfileCommandHandler : ICommandHandler<CreateManufacturerProfileCommand>
{
    private readonly IManufacturerRepository _manufacturerRepository;
    private readonly ICurrentUser _currentUser;

    public CreateManufacturerProfileCommandHandler(IManufacturerRepository manufacturerRepository, ICurrentUser currentUser)
    {
        _manufacturerRepository = manufacturerRepository;
        _currentUser = currentUser;
    }

    public async Task<Result> Handle(CreateManufacturerProfileCommand command)
    {
        if (_currentUser.TenantId is not { } manufacturerId)
        {
            return Result.Fail("Manufacturer id is missing from the token");
        }

        if (await _manufacturerRepository.ExistsAsync(manufacturerId))
        {
            return Result.Fail("Manufacturer profile already exists");
        }

        await _manufacturerRepository.AddAsync(new ManufacturerProfile
        {
            Id = manufacturerId,
            Name = command.Name.Trim(),
            Country = command.Country?.Trim()
        });
        await _manufacturerRepository.SaveChangesAsync();

        return Result.Ok();
    }
}
