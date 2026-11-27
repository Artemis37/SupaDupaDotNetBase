using System.ComponentModel.DataAnnotations;
using Manufacturer.Application.Converters;
using Manufacturer.Application.Dtos;
using Manufacturer.Domain.Enums;
using Manufacturer.Domain.Repositories;
using Shared.Application.Decorators;
using Shared.Application.Interfaces;
using Shared.Application.Models;
using Shared.Application.Security;
using ValidationAttribute = Shared.Application.Decorators.ValidationAttribute;

namespace Manufacturer.Application.Queries
{
    public abstract class PagedQuery
    {
        [Range(1, int.MaxValue, ErrorMessage = "PageNumber must be at least 1")]
        public int PageNumber { get; set; } = 1;

        [Range(1, 100, ErrorMessage = "PageSize must be between 1 and 100")]
        public int PageSize { get; set; } = 10;
    }

    // ----- Current manufacturer profile -----

    public class GetMyManufacturerQuery : IQuery<ManufacturerDto?>
    {
    }

    [Logging]
    public class GetMyManufacturerQueryHandler : IQueryHandler<GetMyManufacturerQuery, ManufacturerDto?>
    {
        private readonly IManufacturerRepository _manufacturerRepository;
        private readonly ICurrentUser _currentUser;

        public GetMyManufacturerQueryHandler(IManufacturerRepository manufacturerRepository, ICurrentUser currentUser)
        {
            _manufacturerRepository = manufacturerRepository;
            _currentUser = currentUser;
        }

        public async Task<ManufacturerDto?> Handle(GetMyManufacturerQuery query)
        {
            if (_currentUser.TenantId is not { } manufacturerId)
            {
                return null;
            }

            var manufacturer = await _manufacturerRepository.GetByIdAsync(manufacturerId);
            return manufacturer == null ? null : DomainConverter.Map(manufacturer);
        }
    }

    // ----- Models with variants and stock -----

    public class GetVehicleModelsQuery : IQuery<List<VehicleModelDto>>
    {
    }

    [Logging]
    public class GetVehicleModelsQueryHandler : IQueryHandler<GetVehicleModelsQuery, List<VehicleModelDto>>
    {
        private readonly IVehicleModelRepository _modelRepository;
        private readonly IVehicleVariantRepository _variantRepository;
        private readonly ICurrentUser _currentUser;

        public GetVehicleModelsQueryHandler(
            IVehicleModelRepository modelRepository,
            IVehicleVariantRepository variantRepository,
            ICurrentUser currentUser)
        {
            _modelRepository = modelRepository;
            _variantRepository = variantRepository;
            _currentUser = currentUser;
        }

        public async Task<List<VehicleModelDto>> Handle(GetVehicleModelsQuery query)
        {
            if (_currentUser.TenantId is not { } manufacturerId)
            {
                return new List<VehicleModelDto>();
            }

            var models = await _modelRepository.GetByManufacturerAsync(manufacturerId);
            var variantIds = models.SelectMany(m => m.Variants).Select(v => v.Id).ToList();
            var availableCounts = await _variantRepository.GetAvailableCountsAsync(variantIds);

            return models.Select(m => DomainConverter.Map(m, availableCounts)).ToList();
        }
    }

    // ----- The manufacturer's vehicles -----

    public class GetVehiclesQuery : PagedQuery, IQuery<PagedResult<VehicleDto>>
    {
        public int? VariantId { get; set; }
        public VehicleStatus? Status { get; set; }

        /// <summary>Matches part of the VIN.</summary>
        public string? SearchText { get; set; }
    }

    [Logging]
    [Validation]
    public class GetVehiclesQueryHandler : IQueryHandler<GetVehiclesQuery, PagedResult<VehicleDto>>
    {
        private readonly IVehicleRepository _vehicleRepository;
        private readonly ICurrentUser _currentUser;

        public GetVehiclesQueryHandler(IVehicleRepository vehicleRepository, ICurrentUser currentUser)
        {
            _vehicleRepository = vehicleRepository;
            _currentUser = currentUser;
        }

        public async Task<PagedResult<VehicleDto>> Handle(GetVehiclesQuery query)
        {
            var (vehicles, totalCount) = await _vehicleRepository.GetPagedAsync(
                _currentUser.TenantId ?? Guid.Empty,
                query.VariantId,
                query.Status,
                query.SearchText,
                query.PageNumber,
                query.PageSize);

            return new PagedResult<VehicleDto>
            {
                Items = DomainConverter.Map(vehicles),
                TotalCount = totalCount,
                PageNumber = query.PageNumber,
                PageSize = query.PageSize
            };
        }
    }

    // ----- Export catalog (all manufacturers, for agencies) -----

    public class GetCatalogQuery : PagedQuery, IQuery<PagedResult<CatalogItemDto>>
    {
        /// <summary>Matches part of the manufacturer, model or variant name.</summary>
        public string? SearchText { get; set; }

        public VehicleType? Type { get; set; }
    }

    [Logging]
    [Validation]
    public class GetCatalogQueryHandler : IQueryHandler<GetCatalogQuery, PagedResult<CatalogItemDto>>
    {
        private readonly IVehicleVariantRepository _variantRepository;

        public GetCatalogQueryHandler(IVehicleVariantRepository variantRepository)
        {
            _variantRepository = variantRepository;
        }

        public async Task<PagedResult<CatalogItemDto>> Handle(GetCatalogQuery query)
        {
            var (items, totalCount) = await _variantRepository.GetCatalogAsync(
                query.SearchText, query.Type, query.PageNumber, query.PageSize);

            return new PagedResult<CatalogItemDto>
            {
                Items = items.Select(DomainConverter.Map).ToList(),
                TotalCount = totalCount,
                PageNumber = query.PageNumber,
                PageSize = query.PageSize
            };
        }
    }

    // ----- Buy requests received by the manufacturer -----

    public class GetBuyRequestsQuery : PagedQuery, IQuery<PagedResult<BuyRequestDto>>
    {
    }

    [Logging]
    [Validation]
    public class GetBuyRequestsQueryHandler : IQueryHandler<GetBuyRequestsQuery, PagedResult<BuyRequestDto>>
    {
        private readonly IBuyRequestRepository _buyRequestRepository;
        private readonly ICurrentUser _currentUser;

        public GetBuyRequestsQueryHandler(IBuyRequestRepository buyRequestRepository, ICurrentUser currentUser)
        {
            _buyRequestRepository = buyRequestRepository;
            _currentUser = currentUser;
        }

        public async Task<PagedResult<BuyRequestDto>> Handle(GetBuyRequestsQuery query)
        {
            var (buyRequests, totalCount) = await _buyRequestRepository.GetPagedByManufacturerAsync(
                _currentUser.TenantId ?? Guid.Empty, query.PageNumber, query.PageSize);

            return new PagedResult<BuyRequestDto>
            {
                Items = buyRequests.Select(DomainConverter.Map).ToList(),
                TotalCount = totalCount,
                PageNumber = query.PageNumber,
                PageSize = query.PageSize
            };
        }
    }
}
