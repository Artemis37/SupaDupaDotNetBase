using System.ComponentModel.DataAnnotations;
using Agency.Domain.Enums;
using Agency.Domain.Models;
using Agency.Domain.Repositories;
using Shared.Application.Decorators;
using Shared.Application.Interfaces;
using Shared.Application.Models;
using Shared.Application.Security;
using ValidationAttribute = Shared.Application.Decorators.ValidationAttribute;

namespace Agency.Application.Commands
{
    /// <summary>Adds a customer to the calling agency. Returns the new customer id.</summary>
    public class CreateCustomerCommand : ICommand<int>
    {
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
    public class CreateCustomerCommandHandler : ICommandHandler<CreateCustomerCommand, int>
    {
        private readonly ICustomerRepository _customerRepository;
        private readonly IAgencyRepository _agencyRepository;
        private readonly ICurrentUser _currentUser;

        public CreateCustomerCommandHandler(
            ICustomerRepository customerRepository,
            IAgencyRepository agencyRepository,
            ICurrentUser currentUser)
        {
            _customerRepository = customerRepository;
            _agencyRepository = agencyRepository;
            _currentUser = currentUser;
        }

        public async Task<Result<int>> Handle(CreateCustomerCommand command)
        {
            if (_currentUser.TenantId is not { } agencyId)
            {
                return Result<int>.Fail("Agency id is missing from the token");
            }

            if (!await _agencyRepository.ExistsAsync(agencyId))
            {
                return Result<int>.Fail("Agency profile not found. Create it first");
            }

            var customer = new Customer
            {
                AgencyId = agencyId,
                FullName = command.FullName.Trim(),
                Email = command.Email?.Trim(),
                PhoneNumber = command.PhoneNumber?.Trim()
            };

            await _customerRepository.AddAsync(customer);
            await _customerRepository.SaveChangesAsync();

            return Result<int>.Ok(customer.Id);
        }
    }

    /// <summary>Sells an imported vehicle (in stock, or reserved by the given order) to a customer and records the sale transaction.</summary>
    public class SellVehicleCommand : ICommand
    {
        public int ImportedVehicleId { get; set; }

        public int CustomerId { get; set; }

        [Range(typeof(decimal), "0.01", "1000000000", ErrorMessage = "SalePrice must be greater than 0")]
        public decimal SalePrice { get; set; }

        public int? OrderId { get; set; }
    }

    [Logging]
    [Validation]
    [Audit]
    public class SellVehicleCommandHandler : ICommandHandler<SellVehicleCommand>
    {
        private readonly IImportedVehicleRepository _importedVehicleRepository;
        private readonly ICustomerRepository _customerRepository;
        private readonly IVehicleTransactionRepository _transactionRepository;

        public SellVehicleCommandHandler(
            IImportedVehicleRepository importedVehicleRepository,
            ICustomerRepository customerRepository,
            IVehicleTransactionRepository transactionRepository)
        {
            _importedVehicleRepository = importedVehicleRepository;
            _customerRepository = customerRepository;
            _transactionRepository = transactionRepository;
        }

        public async Task<Result> Handle(SellVehicleCommand command)
        {
            // Both lookups are limited to the calling agency by the DbContext's agency filter.
            var importedVehicle = await _importedVehicleRepository.GetByIdAsync(command.ImportedVehicleId);
            if (importedVehicle == null)
            {
                return Result.Fail("Vehicle not found in inventory");
            }

            if (importedVehicle.Status == ImportedVehicleStatus.Sold)
            {
                return Result.Fail("Vehicle is already sold");
            }

            if (importedVehicle.Status == ImportedVehicleStatus.Reserved && importedVehicle.ReservedByOrderId != command.OrderId)
            {
                return Result.Fail("Vehicle is reserved for another order");
            }

            var customer = await _customerRepository.GetByIdAsync(command.CustomerId);
            if (customer == null)
            {
                return Result.Fail("Customer not found");
            }

            var now = DateTime.UtcNow;

            importedVehicle.Status = ImportedVehicleStatus.Sold;
            importedVehicle.SoldAt = now;
            importedVehicle.SalePrice = command.SalePrice;
            importedVehicle.CustomerId = customer.Id;
            importedVehicle.ConcurrencyStamp = Guid.NewGuid();

            await _transactionRepository.AddAsync(new VehicleTransaction
            {
                AgencyId = importedVehicle.AgencyId,
                ImportedVehicleId = importedVehicle.Id,
                Type = TransactionType.Sale,
                Amount = command.SalePrice,
                CustomerId = customer.Id,
                OccurredAt = now
            });

            await _transactionRepository.SaveChangesAsync();

            return Result.Ok();
        }
    }
}
