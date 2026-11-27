using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Agency.Application.Ports;
using Microsoft.Extensions.Logging;
using Shared.Application.Exceptions;
using Shared.Application.Models;

namespace Agency.Infrastructure.Http;

public class ManufacturerServiceOptions
{
    public const string SectionName = "Services:Manufacturer";

    /// <summary>Base URL of the Manufacturer service, e.g. https://localhost:7102.</summary>
    [Required, Url]
    public string BaseUrl { get; set; } = string.Empty;

    [Range(1, 300)]
    public int TimeoutSeconds { get; set; } = 10;
}

public sealed class ManufacturerClient : IManufacturerClient
{
    private const string ServiceName = "Manufacturer";

    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    private readonly HttpClient _httpClient;
    private readonly ILogger<ManufacturerClient> _logger;

    public ManufacturerClient(HttpClient httpClient, ILogger<ManufacturerClient> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<Result<ManufacturerBuyResponse>> CreateBuyRequestAsync(
        ManufacturerBuyRequest request, CancellationToken cancellationToken = default)
    {
        HttpResponseMessage response;
        try
        {
            response = await _httpClient.PostAsJsonAsync("api/buy-requests", request, JsonOptions, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Manufacturer service could not be reached");
            throw new ExternalServiceUnavailableException(ServiceName, ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Manufacturer service timed out");
            throw new ExternalServiceUnavailableException(ServiceName, ex);
        }

        using (response)
        {
            if ((int)response.StatusCode >= 500 || response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                _logger.LogWarning("Manufacturer service returned {StatusCode}", (int)response.StatusCode);
                throw new ExternalServiceUnavailableException(ServiceName);
            }

            var body = await ReadBodyAsync(response, cancellationToken);

            if (response.IsSuccessStatusCode && body is { Success: true, Data: not null })
            {
                return Result<ManufacturerBuyResponse>.Ok(body.Data);
            }

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return Result<ManufacturerBuyResponse>.Fail("Manufacturer service rejected the request: not authorized");
            }

            return Result<ManufacturerBuyResponse>.Fail(
                body?.Message is { Length: > 0 } message
                    ? message
                    : $"Manufacturer service rejected the request ({(int)response.StatusCode})");
        }
    }

    private async Task<ApiResponse<ManufacturerBuyResponse>?> ReadBodyAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<ApiResponse<ManufacturerBuyResponse>>(JsonOptions, cancellationToken);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            _logger.LogWarning(ex, "Manufacturer service returned an unreadable body ({StatusCode})", (int)response.StatusCode);
            return null;
        }
    }

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }
}
