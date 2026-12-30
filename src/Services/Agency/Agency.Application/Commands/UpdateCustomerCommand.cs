using System.ComponentModel.DataAnnotations;
using Agency.Domain.Repositories;
using Shared.Application.Decorators;
using Shared.Application.Interfaces;
using Shared.Application.Models;
using ValidationAttribute = Shared.Application.Decorators.ValidationAttribute;

namespace Agency.Application.Commands;

/// <summary>Corrects one of the calling agency's customers.</summary>
public class UpdateCustomerCommand : ICommand
{
    public int Id { get; set; }

    // @BR-platform-ui-007
    [Required(ErrorMessage = "FullName is required")]
    [StringLength(200, MinimumLength = 2, ErrorMessage = "FullName must be between 2 and 200 characters")]
    public string FullName { get; set; } = string.Empty;

    [EmailAddress(ErrorMessage = "Email is not valid")]
    [StringLength(254)]
    public string? Email { get; set; }

    [Phone(ErrorMessage = "PhoneNumber is not valid")]
    [StringLength(30)]
    public string? PhoneNumber { get; set; }
}

[Logging]
[Validation]
public class UpdateCustomerCommandHandler : ICommandHandler<UpdateCustomerCommand>
{
    private readonly ICustomerRepository _customerRepository;

    public UpdateCustomerCommandHandler(ICustomerRepository customerRepository)
    {
        _customerRepository = customerRepository;
    }

    public async Task<Result> Handle(UpdateCustomerCommand command)
    {
        // @BR-platform-ui-002
        // The DbContext's agency filter hides other agencies' customers, so theirs are "not found".
        var customer = await _customerRepository.GetByIdAsync(command.Id);
        if (customer == null)
        {
            return Result.Fail("Customer not found");
        }

        customer.FullName = command.FullName.Trim();
        customer.Email = command.Email?.Trim();
        customer.PhoneNumber = command.PhoneNumber?.Trim();

        await _customerRepository.UpdateAsync(customer);
        await _customerRepository.SaveChangesAsync();

        return Result.Ok();
    }
}
