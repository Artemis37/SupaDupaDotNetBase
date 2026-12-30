using Agency.Domain.Enums;
using Agency.Domain.Models;
using Shared.Application.Interfaces;
using Shared.Application.Market;

namespace Agency.Domain.Repositories
{
    /// <summary>Figures of every agency on every shard, whoever asks. Agencies with nothing to count are left out.</summary>
    public interface IMarketRepository
    {
        Task<List<CompanySales>> GetSalesAsync(SalesPeriod period);

        Task<List<CompanyStock>> GetStockAsync();
    }

    public interface IAgencyRepository : IRepository<AgencyProfile>
    {
        Task<bool> ExistsAsync(Guid id);
    }

    /// <summary>Local copies of Manufacturer service models, variants and vehicles.</summary>
    public interface IVehicleCatalogRepository
    {
        /// <summary>Adds new copies and refreshes existing ones (matched by the Manufacturer service ids). Not saved until SaveChanges.</summary>
        Task UpsertAsync(
            IReadOnlyCollection<VehicleModel> models,
            IReadOnlyCollection<VehicleVariant> variants,
            IReadOnlyCollection<Vehicle> vehicles);
    }

    public interface IImportedVehicleRepository : IRepository<ImportedVehicle>
    {
        /// <summary>Imported vehicles of the calling agency, with vehicle, variant and model loaded.</summary>
        Task<(List<ImportedVehicle> Items, int TotalCount)> GetPagedAsync(
            ImportedVehicleStatus? status, string? searchText, IReadOnlyCollection<int>? ids, int pageNumber, int pageSize);

        Task<List<ImportedVehicle>> GetByIdsWithDetailsAsync(IReadOnlyCollection<int> ids);
    }

    public interface ICustomerRepository : IRepository<Customer>
    {
        Task<(List<Customer> Items, int TotalCount)> GetPagedAsync(
            string? searchText, IReadOnlyCollection<int>? ids, int pageNumber, int pageSize);
    }

    public interface IVehicleTransactionRepository : IRepository<VehicleTransaction>
    {
        Task<(List<VehicleTransaction> Items, int TotalCount)> GetPagedAsync(TransactionType? type, int pageNumber, int pageSize);

        Task<bool> CustomerHasSalesAsync(int customerId);
    }
}
