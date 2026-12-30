using System.ComponentModel.DataAnnotations;
using Agency.Application.Converters;
using Agency.Application.Dtos;
using Agency.Domain.Enums;
using Agency.Domain.Repositories;
using Shared.Application.Decorators;
using Shared.Application.Interfaces;
using Shared.Application.Models;
using Shared.Application.Security;
using ValidationAttribute = Shared.Application.Decorators.ValidationAttribute;

namespace Agency.Application.Queries
{
    public abstract class PagedQuery
    {
        [Range(1, int.MaxValue, ErrorMessage = "PageNumber must be at least 1")]
        public int PageNumber { get; set; } = 1;

        [Range(1, 100, ErrorMessage = "PageSize must be between 1 and 100")]
        public int PageSize { get; set; } = 10;
    }

    /// <summary>A paged list that can be narrowed to known records.</summary>
    public abstract class PagedLookupQuery : PagedQuery
    {
        public const int MaxIds = 100;

        /// <summary>Returns only these records. Leave empty for all.</summary>
        [MaxLength(MaxIds, ErrorMessage = "Ids must not be more than 100")]
        public List<int>? Ids { get; set; }
    }

    public class GetMyAgencyQuery : IQuery<AgencyDto?>
    {
    }

    [Logging]
    public class GetMyAgencyQueryHandler : IQueryHandler<GetMyAgencyQuery, AgencyDto?>
    {
        private readonly IAgencyRepository _agencyRepository;
        private readonly ICurrentUser _currentUser;

        public GetMyAgencyQueryHandler(IAgencyRepository agencyRepository, ICurrentUser currentUser)
        {
            _agencyRepository = agencyRepository;
            _currentUser = currentUser;
        }

        public async Task<AgencyDto?> Handle(GetMyAgencyQuery query)
        {
            if (_currentUser.TenantId is not { } agencyId)
            {
                return null;
            }

            var agency = await _agencyRepository.GetByIdAsync(agencyId);
            return agency == null ? null : DomainConverter.Map(agency);
        }
    }

    public class GetInventoryQuery : PagedLookupQuery, IQuery<PagedResult<InventoryItemDto>>
    {
        public ImportedVehicleStatus? Status { get; set; }

        /// <summary>Matches part of the VIN, model or variant name.</summary>
        public string? SearchText { get; set; }
    }

    [Logging]
    [Validation]
    public class GetInventoryQueryHandler : IQueryHandler<GetInventoryQuery, PagedResult<InventoryItemDto>>
    {
        private readonly IImportedVehicleRepository _importedVehicleRepository;

        public GetInventoryQueryHandler(IImportedVehicleRepository importedVehicleRepository)
        {
            _importedVehicleRepository = importedVehicleRepository;
        }

        public async Task<PagedResult<InventoryItemDto>> Handle(GetInventoryQuery query)
        {
            var (items, totalCount) = await _importedVehicleRepository.GetPagedAsync(
                query.Status, query.SearchText, query.Ids, query.PageNumber, query.PageSize);

            return new PagedResult<InventoryItemDto>
            {
                Items = items.Select(DomainConverter.Map).ToList(),
                TotalCount = totalCount,
                PageNumber = query.PageNumber,
                PageSize = query.PageSize
            };
        }
    }

    public class GetCustomersQuery : PagedLookupQuery, IQuery<PagedResult<CustomerDto>>
    {
        /// <summary>Matches part of the name, email or phone number.</summary>
        public string? SearchText { get; set; }
    }

    [Logging]
    [Validation]
    public class GetCustomersQueryHandler : IQueryHandler<GetCustomersQuery, PagedResult<CustomerDto>>
    {
        private readonly ICustomerRepository _customerRepository;

        public GetCustomersQueryHandler(ICustomerRepository customerRepository)
        {
            _customerRepository = customerRepository;
        }

        public async Task<PagedResult<CustomerDto>> Handle(GetCustomersQuery query)
        {
            var (items, totalCount) = await _customerRepository.GetPagedAsync(
                query.SearchText, query.Ids, query.PageNumber, query.PageSize);

            return new PagedResult<CustomerDto>
            {
                Items = items.Select(DomainConverter.Map).ToList(),
                TotalCount = totalCount,
                PageNumber = query.PageNumber,
                PageSize = query.PageSize
            };
        }
    }

    public class GetTransactionsQuery : PagedQuery, IQuery<PagedResult<TransactionDto>>
    {
        public TransactionType? Type { get; set; }
    }

    [Logging]
    [Validation]
    public class GetTransactionsQueryHandler : IQueryHandler<GetTransactionsQuery, PagedResult<TransactionDto>>
    {
        private readonly IVehicleTransactionRepository _transactionRepository;

        public GetTransactionsQueryHandler(IVehicleTransactionRepository transactionRepository)
        {
            _transactionRepository = transactionRepository;
        }

        public async Task<PagedResult<TransactionDto>> Handle(GetTransactionsQuery query)
        {
            var (items, totalCount) = await _transactionRepository.GetPagedAsync(query.Type, query.PageNumber, query.PageSize);

            return new PagedResult<TransactionDto>
            {
                Items = items.Select(DomainConverter.Map).ToList(),
                TotalCount = totalCount,
                PageNumber = query.PageNumber,
                PageSize = query.PageSize
            };
        }
    }
}
