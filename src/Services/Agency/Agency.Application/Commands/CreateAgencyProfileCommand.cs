using System.ComponentModel.DataAnnotations;
using Agency.Domain.Models;
using Agency.Domain.Repositories;
using Shared.Application.Decorators;
using Shared.Application.Interfaces;
using Shared.Application.Models;
using Shared.Application.Security;
using ValidationAttribute = Shared.Application.Decorators.ValidationAttribute;

namespace Agency.Application.Commands;

/// <summary>Creates the profile of the calling agency account in the agency's shard.</summary>
public class CreateAgencyProfileCommand : ICommand
{
    [Required(ErrorMessage = "Name is required")]
    [StringLength(200, MinimumLength = 2, ErrorMessage = "Name must be between 2 and 200 characters")]
    public string Name { get; set; } = string.Empty;

    [StringLength(300)]
    public string? Address { get; set; }
}

[Logging]
[Validation]
public class CreateAgencyProfileCommandHandler : ICommandHandler<CreateAgencyProfileCommand>
{
    private readonly IAgencyRepository _agencyRepository;
    private readonly ICurrentUser _currentUser;

    public CreateAgencyProfileCommandHandler(IAgencyRepository agencyRepository, ICurrentUser currentUser)
    {
        _agencyRepository = agencyRepository;
        _currentUser = currentUser;
    }

    public async Task<Result> Handle(CreateAgencyProfileCommand command)
    {
        if (_currentUser.TenantId is not { } agencyId)
        {
            return Result.Fail("Agency id is missing from the token");
        }

        if (await _agencyRepository.ExistsAsync(agencyId))
        {
            return Result.Fail("Agency profile already exists");
        }

        await _agencyRepository.AddAsync(new AgencyProfile
        {
            Id = agencyId,
            Name = command.Name.Trim(),
            Address = command.Address?.Trim()
        });
        await _agencyRepository.SaveChangesAsync();

        return Result.Ok();
    }
}
