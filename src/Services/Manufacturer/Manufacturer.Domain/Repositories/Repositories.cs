using Manufacturer.Domain.Enums;
using Manufacturer.Domain.Models;
using Manufacturer.Domain.ReadModels;
using Shared.Application.Interfaces;
using Shared.Application.Market;

namespace Manufacturer.Domain.Repositories
{
    public interface IManufacturerRepository : IRepository<ManufacturerProfile>
    {
        Task<bool> ExistsAsync(Guid id);
    }

    public interface IVehicleModelRepository : IRepository<VehicleModel>
    {
        /// <summary>Whether another of the manufacturer's models has this name, ignoring case.</summary>
        Task<bool> NameExistsAsync(Guid manufacturerId, string name, int? exceptModelId = null);

        Task<int> CountVariantsAsync(int modelId);

        /// <summary>The manufacturer's models with their variants.</summary>
        Task<List<VehicleModel>> GetByManufacturerAsync(Guid manufacturerId);
    }

    public interface IVehicleVariantRepository : IRepository<VehicleVariant>
    {
        /// <summary>Variant with its model and the model's manufacturer, or null.</summary>
        Task<VehicleVariant?> GetWithModelAsync(int id);

        /// <summary>Number of available vehicles per variant id (variants without stock are omitted).</summary>
        Task<Dictionary<int, int>> GetAvailableCountsAsync(IReadOnlyCollection<int> variantIds);

        /// <summary>Number of the variant's vehicles, sold ones included.</summary>
        Task<int> CountVehiclesAsync(int variantId);

        Task<(List<CatalogEntry> Items, int TotalCount)> GetCatalogAsync(string? searchText, VehicleType? type, int pageNumber, int pageSize);
    }

    public interface IVehicleRepository : IRepository<Vehicle>
    {
        Task<bool> VinExistsAsync(string vin);

        Task<(List<Vehicle> Vehicles, int TotalCount)> GetPagedAsync(
            Guid manufacturerId, int? variantId, VehicleStatus? status, string? searchText, int pageNumber, int pageSize);

        /// <summary>The next vehicles of every manufacturer after <paramref name="afterId"/>, by id, with details loaded.</summary>
        Task<List<Vehicle>> GetAfterAsync(int afterId, int take);

        /// <summary>Tracked vehicles with variant, model and manufacturer loaded.</summary>
        Task<List<Vehicle>> GetByIdsWithDetailsAsync(IReadOnlyCollection<int> ids);

        /// <summary>Up to <paramref name="take"/> tracked available vehicles of the variant (oldest first), with details loaded.</summary>
        Task<List<Vehicle>> GetAvailableByVariantAsync(int variantId, int take);
    }

    /// <summary>Figures of every manufacturer, whoever asks. Manufacturers with nothing to count are left out.</summary>
    public interface IMarketRepository
    {
        Task<List<CompanySales>> GetSalesAsync(SalesPeriod period);

        Task<List<CompanyStock>> GetStockAsync();
    }

    public interface IBuyRequestRepository : IRepository<BuyRequest>
    {
        Task<(List<BuyRequest> BuyRequests, int TotalCount)> GetPagedByManufacturerAsync(Guid manufacturerId, int pageNumber, int pageSize);
    }
}
