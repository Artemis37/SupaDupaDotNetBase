using Shared.Application.Models;
using Shared.Web.Http;
using Sync.Api.Data;

namespace Sync.Api.Services;

public sealed class ManufacturerClient
{
    private readonly HttpClient _httpClient;

    public ManufacturerClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public Task<Result<List<SyncedVehicle>>> GetVehiclesAsync(int afterId, int take) =>
        _httpClient.CallAsync<List<SyncedVehicle>>(
            "Manufacturer", HttpMethod.Get, $"api/vehicle-feed?afterId={afterId}&take={take}");
}
