using System.ComponentModel.DataAnnotations;
using Agency.Domain.Repositories;
using Shared.Application.Decorators;
using Shared.Application.Interfaces;
using Shared.Application.Models;
using Shared.Application.Security;
using ValidationAttribute = Shared.Application.Decorators.ValidationAttribute;

namespace Agency.Application.Commands;

/// <summary>Corrects the calling agency's profile.</summary>
public class UpdateAgencyProfileCommand : ICommand
{
    // @BR-platform-ui-007
    [Required(ErrorMessage = "Name is required")]
    [StringLength(200, MinimumLength = 2, ErrorMessage = "Name must be between 2 and 200 characters")]
    public string Name { get; set; } = string.Empty;

    [StringLength(300)]
    public string? Address { get; set; }
}

[Logging]
[Validation]
public class UpdateAgencyProfileCommandHandler : ICommandHandler<UpdateAgencyProfileCommand>
{
    private readonly IAgencyRepository _agencyRepository;
    private readonly ICurrentUser _currentUser;

    public UpdateAgencyProfileCommandHandler(IAgencyRepository agencyRepository, ICurrentUser currentUser)
    {
        _agencyRepository = agencyRepository;
        _currentUser = currentUser;
    }

    public async Task<Result> Handle(UpdateAgencyProfileCommand command)
    {
        if (_currentUser.TenantId is not { } agencyId)
        {
            return Result.Fail("Agency id is missing from the token");
        }

        // @BR-platform-ui-008
        var agency = await _agencyRepository.GetByIdAsync(agencyId);
        if (agency == null)
        {
            return Result.Fail("Agency profile not found. Create it first");
        }

        agency.Name = command.Name.Trim();
        agency.Address = command.Address?.Trim();

        await _agencyRepository.UpdateAsync(agency);
        await _agencyRepository.SaveChangesAsync();

        return Result.Ok();
    }
}
