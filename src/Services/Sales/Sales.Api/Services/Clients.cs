using Shared.Application.Models;
using Shared.Web.Http;

namespace Sales.Api.Services;

public sealed class AgencyClient
{
    private readonly HttpClient _httpClient;

    public AgencyClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public Task<Result<object>> ReserveAsync(int importedVehicleId, int orderId) =>
        _httpClient.CallAsync<object>("Agency", HttpMethod.Post, $"api/inventory/{importedVehicleId}/reserve", new { orderId });

    public Task<Result<object>> SellAsync(int importedVehicleId, int orderId, int customerId, decimal salePrice) =>
        _httpClient.CallAsync<object>("Agency", HttpMethod.Post, $"api/inventory/{importedVehicleId}/sell", new { orderId, customerId, salePrice });
}

public sealed class PaymentClient
{
    private readonly HttpClient _httpClient;

    public PaymentClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public Task<Result<PaymentResponse>> ChargeAsync(int orderId, decimal amount) =>
        _httpClient.CallAsync<PaymentResponse>("Payment", HttpMethod.Post, "api/payments", new { orderId, amount });
}

public sealed record PaymentResponse(int Id, string Status);
