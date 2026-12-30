using Agency.Domain.Enums;
using Agency.Domain.Models;
using Agency.Domain.Repositories;
using Agency.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Shared.Infrastructure.Data;

namespace Agency.Infrastructure.Repositories
{
    public class AgencyRepository : EfRepository<AgencyProfile, AgencyDbContext>, IAgencyRepository
    {
        public AgencyRepository(AgencyDbContext context) : base(context)
        {
        }

        public Task<bool> ExistsAsync(Guid id)
        {
            return Set.IgnoreQueryFilters().AnyAsync(a => a.Id == id);
        }
    }

    public class VehicleCatalogRepository : IVehicleCatalogRepository
    {
        private readonly AgencyDbContext _context;

        public VehicleCatalogRepository(AgencyDbContext context)
        {
            _context = context;
        }

        public async Task UpsertAsync(
            IReadOnlyCollection<VehicleModel> models,
            IReadOnlyCollection<VehicleVariant> variants,
            IReadOnlyCollection<Vehicle> vehicles)
        {
            await UpsertAsync(_context.VehicleModels, models, m => m.Id, (target, source) =>
            {
                target.ManufacturerId = source.ManufacturerId;
                target.ManufacturerName = source.ManufacturerName;
                target.Name = source.Name;
                target.Type = source.Type;
                target.SyncedAt = source.SyncedAt;
            });

            await UpsertAsync(_context.VehicleVariants, variants, v => v.Id, (target, source) =>
            {
                target.ModelId = source.ModelId;
                target.Name = source.Name;
                target.ManufacturerPrice = source.ManufacturerPrice;
                target.SyncedAt = source.SyncedAt;
            });

            await UpsertAsync(_context.Vehicles, vehicles, v => v.Id, (target, source) =>
            {
                target.VariantId = source.VariantId;
                target.Vin = source.Vin;
                target.Color = source.Color;
                target.SyncedAt = source.SyncedAt;
            });
        }

        private static async Task UpsertAsync<T>(
            DbSet<T> set,
            IReadOnlyCollection<T> incoming,
            Func<T, int> key,
            Action<T, T> copy) where T : class
        {
            if (incoming.Count == 0)
            {
                return;
            }

            var ids = incoming.Select(key).ToList();
            var existing = await set
                .Where(e => ids.Contains(EF.Property<int>(e, "Id")))
                .ToDictionaryAsync(key);

            foreach (var item in incoming)
            {
                if (existing.TryGetValue(key(item), out var current))
                {
                    copy(current, item);
                }
                else
                {
                    await set.AddAsync(item);
                }
            }
        }
    }

    public class ImportedVehicleRepository : EfRepository<ImportedVehicle, AgencyDbContext>, IImportedVehicleRepository
    {
        public ImportedVehicleRepository(AgencyDbContext context) : base(context)
        {
        }

        public async Task<(List<ImportedVehicle> Items, int TotalCount)> GetPagedAsync(
            ImportedVehicleStatus? status, string? searchText, IReadOnlyCollection<int>? ids, int pageNumber, int pageSize)
        {
            var query = WithDetails().AsNoTracking();

            if (ids is { Count: > 0 })
            {
                query = query.Where(v => ids.Contains(v.Id));
            }

            if (status.HasValue)
            {
                query = query.Where(v => v.Status == status.Value);
            }

            if (!string.IsNullOrWhiteSpace(searchText))
            {
                // TODO: Extend to full-text search
                var search = searchText.Trim().ToLower();
                query = query.Where(v =>
                    v.Vehicle!.Vin.ToLower().Contains(search) ||
                    v.Vehicle.Variant!.Name.ToLower().Contains(search) ||
                    v.Vehicle.Variant.Model!.Name.ToLower().Contains(search));
            }

            var totalCount = await query.CountAsync();

            var items = await query
                .OrderByDescending(v => v.Id)
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return (items, totalCount);
        }

        public Task<List<ImportedVehicle>> GetByIdsWithDetailsAsync(IReadOnlyCollection<int> ids)
        {
            return WithDetails()
                .Where(v => ids.Contains(v.Id))
                .OrderBy(v => v.Id)
                .ToListAsync();
        }

        private IQueryable<ImportedVehicle> WithDetails()
        {
            return Set
                .Include(v => v.Vehicle)
                    .ThenInclude(vehicle => vehicle!.Variant)
                        .ThenInclude(variant => variant!.Model);
        }
    }

    public class CustomerRepository : EfRepository<Customer, AgencyDbContext>, ICustomerRepository
    {
        public CustomerRepository(AgencyDbContext context) : base(context)
        {
        }

        public async Task<(List<Customer> Items, int TotalCount)> GetPagedAsync(
            string? searchText, IReadOnlyCollection<int>? ids, int pageNumber, int pageSize)
        {
            var query = Set.AsNoTracking();

            if (ids is { Count: > 0 })
            {
                query = query.Where(c => ids.Contains(c.Id));
            }

            if (!string.IsNullOrWhiteSpace(searchText))
            {
                var search = searchText.Trim().ToLower();
                query = query.Where(c =>
                    c.FullName.ToLower().Contains(search) ||
                    (c.Email != null && c.Email.ToLower().Contains(search)) ||
                    (c.PhoneNumber != null && c.PhoneNumber.Contains(search)));
            }

            var totalCount = await query.CountAsync();

            var items = await query
                .OrderBy(c => c.FullName)
                .ThenBy(c => c.Id)
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return (items, totalCount);
        }
    }

    public class VehicleTransactionRepository : EfRepository<VehicleTransaction, AgencyDbContext>, IVehicleTransactionRepository
    {
        public VehicleTransactionRepository(AgencyDbContext context) : base(context)
        {
        }

        public async Task<(List<VehicleTransaction> Items, int TotalCount)> GetPagedAsync(TransactionType? type, int pageNumber, int pageSize)
        {
            var query = Set.AsNoTracking();

            if (type.HasValue)
            {
                query = query.Where(t => t.Type == type.Value);
            }

            var totalCount = await query.CountAsync();

            var items = await query
                .Include(t => t.ImportedVehicle)
                    .ThenInclude(v => v!.Vehicle)
                .Include(t => t.Customer)
                .OrderByDescending(t => t.Id)
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return (items, totalCount);
        }

        public Task<bool> CustomerHasSalesAsync(int customerId)
        {
            return Set.AnyAsync(t => t.CustomerId == customerId && t.Type == TransactionType.Sale);
        }
    }
}
