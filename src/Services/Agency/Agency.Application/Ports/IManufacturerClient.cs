using Agency.Domain.Enums;
using Shared.Application.Exceptions;
using Shared.Application.Models;

namespace Agency.Application.Ports
{
    /// <summary>
    /// HTTP client for the Manufacturer service. The caller's token is forwarded, so the
    /// Manufacturer service sees the agency account making the request.
    /// </summary>
    public interface IManufacturerClient
    {
        /// <summary>
        /// Sends a buy request. Returns a failed result when the Manufacturer service rejects it
        /// (e.g. insufficient stock) and throws <see cref="ExternalServiceUnavailableException"/>
        /// when the service cannot be reached.
        /// </summary>
        Task<Result<ManufacturerBuyResponse>> CreateBuyRequestAsync(ManufacturerBuyRequest request, CancellationToken cancellationToken = default);
    }

    // Contracts of the Manufacturer service's POST api/buy-requests (kept here so the services stay independent).

    public class ManufacturerBuyRequest
    {
        public int? VariantId { get; set; }
        public int? Quantity { get; set; }
        public List<int>? VehicleIds { get; set; }
    }

    public class ManufacturerBuyResponse
    {
        public int Id { get; set; }
        public Guid ManufacturerId { get; set; }
        public string ManufacturerName { get; set; } = string.Empty;
        public Guid AgencyId { get; set; }
        public string Status { get; set; } = string.Empty;
        public decimal TotalAmount { get; set; }
        public DateTime RequestedAt { get; set; }
        public List<ManufacturerBuyVehicle> Vehicles { get; set; } = new();
    }

    public class ManufacturerBuyVehicle
    {
        public int VehicleId { get; set; }
        public string Vin { get; set; } = string.Empty;
        public string Color { get; set; } = string.Empty;
        public decimal UnitPrice { get; set; }
        public int VariantId { get; set; }
        public string VariantName { get; set; } = string.Empty;
        public int ModelId { get; set; }
        public string ModelName { get; set; } = string.Empty;
        public VehicleType Type { get; set; }
    }
}
