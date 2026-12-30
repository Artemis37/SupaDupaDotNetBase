using Agency.Domain.Repositories;
using Shared.Application.Decorators;
using Shared.Application.Interfaces;
using Shared.Application.Models;

namespace Agency.Application.Commands;

/// <summary>Removes (soft deletes) a customer who has bought nothing.</summary>
public class DeleteCustomerCommand : ICommand
{
    public int Id { get; set; }
}

[Logging]
public class DeleteCustomerCommandHandler : ICommandHandler<DeleteCustomerCommand>
{
    private readonly ICustomerRepository _customerRepository;
    private readonly IVehicleTransactionRepository _transactionRepository;

    public DeleteCustomerCommandHandler(
        ICustomerRepository customerRepository,
        IVehicleTransactionRepository transactionRepository)
    {
        _customerRepository = customerRepository;
        _transactionRepository = transactionRepository;
    }

    public async Task<Result> Handle(DeleteCustomerCommand command)
    {
        // @BR-platform-ui-002
        var customer = await _customerRepository.GetByIdAsync(command.Id);
        if (customer == null)
        {
            return Result.Fail("Customer not found");
        }

        // @BR-platform-ui-011
        // @ADR-platform-ui-005
        if (await _transactionRepository.CustomerHasSalesAsync(customer.Id))
        {
            return Result.Fail("Customer has purchases and can't be deleted");
        }

        await _customerRepository.DeleteAsync(customer);
        await _customerRepository.SaveChangesAsync();

        return Result.Ok();
    }
}
