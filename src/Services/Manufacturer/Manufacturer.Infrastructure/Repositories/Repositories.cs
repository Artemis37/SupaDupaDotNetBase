using Manufacturer.Domain.Enums;
using Manufacturer.Domain.Models;
using Manufacturer.Domain.ReadModels;
using Manufacturer.Domain.Repositories;
using Manufacturer.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Shared.Application.Market;
using Shared.Infrastructure.Data;

namespace Manufacturer.Infrastructure.Repositories
{
    public class ManufacturerRepository : EfRepository<ManufacturerProfile, ManufacturerDbContext>, IManufacturerRepository
    {
        public ManufacturerRepository(ManufacturerDbContext context) : base(context)
        {
        }

        public Task<bool> ExistsAsync(Guid id)
        {
            return Set.IgnoreQueryFilters().AnyAsync(m => m.Id == id);
        }
    }

    public class VehicleModelRepository : EfRepository<VehicleModel, ManufacturerDbContext>, IVehicleModelRepository
    {
        public VehicleModelRepository(ManufacturerDbContext context) : base(context)
        {
        }

        public Task<bool> NameExistsAsync(Guid manufacturerId, string name, int? exceptModelId = null)
        {
            // @BR-platform-ui-005: the query filter leaves out deleted models, so their names are free again.
            var lowered = name.ToLower();
            return Set.AnyAsync(m => m.ManufacturerId == manufacturerId && m.Id != exceptModelId && m.Name.ToLower() == lowered);
        }

        public Task<int> CountVariantsAsync(int modelId)
        {
            return Context.VehicleVariants.CountAsync(v => v.ModelId == modelId);
        }

        public Task<List<VehicleModel>> GetByManufacturerAsync(Guid manufacturerId)
        {
            return Set
                .AsNoTracking()
                .Include(m => m.Variants)
                .Where(m => m.ManufacturerId == manufacturerId)
                .OrderBy(m => m.Id)
                .ToListAsync();
        }
    }

    public class VehicleVariantRepository : EfRepository<VehicleVariant, ManufacturerDbContext>, IVehicleVariantRepository
    {
        public VehicleVariantRepository(ManufacturerDbContext context) : base(context)
        {
        }

        public Task<VehicleVariant?> GetWithModelAsync(int id)
        {
            return Set
                .Include(v => v.Model)
                    .ThenInclude(m => m!.Manufacturer)
                .FirstOrDefaultAsync(v => v.Id == id);
        }

        public async Task<Dictionary<int, int>> GetAvailableCountsAsync(IReadOnlyCollection<int> variantIds)
        {
            if (variantIds.Count == 0)
            {
                return new Dictionary<int, int>();
            }

            return await Context.Vehicles
                .Where(v => variantIds.Contains(v.VariantId) && v.Status == VehicleStatus.Available)
                .GroupBy(v => v.VariantId)
                .Select(g => new { VariantId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.VariantId, x => x.Count);
        }

        public Task<int> CountVehiclesAsync(int variantId)
        {
            return Context.Vehicles.CountAsync(v => v.VariantId == variantId);
        }

        public async Task<(List<CatalogEntry> Items, int TotalCount)> GetCatalogAsync(
            string? searchText, VehicleType? type, int pageNumber, int pageSize)
        {
            var query = Set.AsNoTracking()
                .Select(v => new CatalogEntry
                {
                    ManufacturerId = v.ManufacturerId,
                    ManufacturerName = v.Model!.Manufacturer!.Name,
                    ModelId = v.ModelId,
                    ModelName = v.Model.Name,
                    Type = v.Model.Type,
                    VariantId = v.Id,
                    VariantName = v.Name,
                    Price = v.Price,
                    AvailableCount = Context.Vehicles.Count(x => x.VariantId == v.Id && x.Status == VehicleStatus.Available)
                })
                .Where(e => e.AvailableCount > 0);

            if (type.HasValue)
            {
                query = query.Where(e => e.Type == type.Value);
            }

            if (!string.IsNullOrWhiteSpace(searchText))
            {
                // TODO: Extend to full-text search
                var search = searchText.Trim().ToLower();
                query = query.Where(e =>
                    e.ManufacturerName.ToLower().Contains(search) ||
                    e.ModelName.ToLower().Contains(search) ||
                    e.VariantName.ToLower().Contains(search));
            }

            var totalCount = await query.CountAsync();

            var items = await query
                .OrderBy(e => e.ManufacturerName)
                .ThenBy(e => e.ModelName)
                .ThenBy(e => e.VariantName)
                .ThenBy(e => e.VariantId)
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return (items, totalCount);
        }
    }

    public class VehicleRepository : EfRepository<Vehicle, ManufacturerDbContext>, IVehicleRepository
    {
        public VehicleRepository(ManufacturerDbContext context) : base(context)
        {
        }

        public Task<bool> VinExistsAsync(string vin)
        {
            // Soft-deleted vehicles still hold their VIN (unique index).
            return Set.IgnoreQueryFilters().AnyAsync(v => v.Vin == vin);
        }

        public async Task<(List<Vehicle> Vehicles, int TotalCount)> GetPagedAsync(
            Guid manufacturerId, int? variantId, VehicleStatus? status, string? searchText, int pageNumber, int pageSize)
        {
            var query = Set.AsNoTracking()
                .Include(v => v.Variant)
                    .ThenInclude(variant => variant!.Model)
                .Where(v => v.ManufacturerId == manufacturerId);

            if (variantId.HasValue)
            {
                query = query.Where(v => v.VariantId == variantId.Value);
            }

            if (status.HasValue)
            {
                query = query.Where(v => v.Status == status.Value);
            }

            if (!string.IsNullOrWhiteSpace(searchText))
            {
                var search = searchText.Trim().ToUpper();
                query = query.Where(v => v.Vin.Contains(search));
            }

            var totalCount = await query.CountAsync();

            var vehicles = await query
                .OrderByDescending(v => v.Id)
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return (vehicles, totalCount);
        }

        public Task<List<Vehicle>> GetAfterAsync(int afterId, int take)
        {
            return WithDetails()
                .AsNoTracking()
                .Where(v => v.Id > afterId)
                .OrderBy(v => v.Id)
                .Take(take)
                .ToListAsync();
        }

        public Task<List<Vehicle>> GetByIdsWithDetailsAsync(IReadOnlyCollection<int> ids)
        {
            return WithDetails()
                .Where(v => ids.Contains(v.Id))
                .ToListAsync();
        }

        public Task<List<Vehicle>> GetAvailableByVariantAsync(int variantId, int take)
        {
            return WithDetails()
                .Where(v => v.VariantId == variantId && v.Status == VehicleStatus.Available)
                .OrderBy(v => v.Id)
                .Take(take)
                .ToListAsync();
        }

        private IQueryable<Vehicle> WithDetails()
        {
            return Set
                .Include(v => v.Variant)
                    .ThenInclude(variant => variant!.Model)
                        .ThenInclude(model => model!.Manufacturer);
        }
    }

    public class MarketRepository : IMarketRepository
    {
        private readonly ManufacturerDbContext _context;

        public MarketRepository(ManufacturerDbContext context)
        {
            _context = context;
        }

        // @BR-dashboard-004 @BR-dashboard-007 @ADR-dashboard-005
        public Task<List<CompanySales>> GetSalesAsync(SalesPeriod period)
        {
            var requests = _context.BuyRequests.Where(r => r.Status == BuyRequestStatus.Accepted);

            if (period.From is { } from)
            {
                requests = requests.Where(r => r.DecidedAt >= from);
            }

            if (period.Until is { } until)
            {
                requests = requests.Where(r => r.DecidedAt < until);
            }

            var sales =
                from request in requests
                join item in _context.BuyRequestItems on request.Id equals item.BuyRequestId
                group item by request.ManufacturerId into sold
                select new { ManufacturerId = sold.Key, Vehicles = sold.Count(), Value = sold.Sum(i => i.UnitPrice) };

            return sales
                .Join(_context.Manufacturers, s => s.ManufacturerId, m => m.Id, (s, m) => new CompanySales(m.Name, s.Vehicles, s.Value))
                .ToListAsync();
        }

        // @BR-dashboard-010
        public Task<List<CompanyStock>> GetStockAsync()
        {
            return _context.Vehicles
                .Where(v => v.Status == VehicleStatus.Available)
                .GroupBy(v => v.ManufacturerId)
                .Select(stock => new { ManufacturerId = stock.Key, Vehicles = stock.Count() })
                .Join(_context.Manufacturers, s => s.ManufacturerId, m => m.Id, (s, m) => new CompanyStock(m.Name, s.Vehicles))
                .ToListAsync();
        }
    }

    public class BuyRequestRepository : EfRepository<BuyRequest, ManufacturerDbContext>, IBuyRequestRepository
    {
        public BuyRequestRepository(ManufacturerDbContext context) : base(context)
        {
        }

        public async Task<(List<BuyRequest> BuyRequests, int TotalCount)> GetPagedByManufacturerAsync(
            Guid manufacturerId, int pageNumber, int pageSize)
        {
            var query = Set.AsNoTracking().Where(r => r.ManufacturerId == manufacturerId);

            var totalCount = await query.CountAsync();

            var buyRequests = await query
                .Include(r => r.Manufacturer)
                .Include(r => r.Items)
                    .ThenInclude(i => i.Vehicle)
                        .ThenInclude(v => v!.Variant)
                            .ThenInclude(variant => variant!.Model)
                .OrderByDescending(r => r.Id)
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .AsSplitQuery()
                .ToListAsync();

            return (buyRequests, totalCount);
        }
    }
}
