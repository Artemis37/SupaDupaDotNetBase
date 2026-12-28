using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shared.Application.Exceptions;
using Shared.Application.Models;
using Shared.Web.Extensions;

namespace Shared.Web.Http;

/// <summary>Plain HTTP calls to our own services: one attempt, one timeout, nothing else.</summary>
public static class ServiceClientExtensions
{
    /// <summary>
    /// Registers a typed client whose address and timeout come from <c>Services:{serviceName}:BaseUrl</c> and
    /// <c>Services:{serviceName}:TimeoutSeconds</c> (default 10).
    /// </summary>
    public static IHttpClientBuilder AddServiceClient<TClient>(this IServiceCollection services, string serviceName)
        where TClient : class
    {
        return services.AddHttpClient<TClient>((sp, client) =>
        {
            var section = sp.GetRequiredService<IConfiguration>().GetSection($"Services:{serviceName}");
            var baseUrl = section["BaseUrl"]
                ?? throw new InvalidOperationException($"Services:{serviceName}:BaseUrl is not configured.");

            client.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");
            client.Timeout = TimeSpan.FromSeconds(section.GetValue("TimeoutSeconds", 10));
        });
    }

    /// <summary>
    /// Sends a request and unwraps the <see cref="ApiResponse{T}"/>. A rejected request (4xx) is a failed result;
    /// no answer in time, or a 5xx, throws <see cref="ExternalServiceUnavailableException"/>.
    /// </summary>
    public static async Task<Result<T>> CallAsync<T>(
        this HttpClient client, string serviceName, HttpMethod method, string url, object? body = null)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body != null)
        {
            request.Content = JsonContent.Create(body, options: ServiceDefaultsExtensions.JsonOptions);
        }

        try
        {
            using var response = await client.SendAsync(request);
            if ((int)response.StatusCode >= 500)
            {
                throw new ExternalServiceUnavailableException(serviceName);
            }

            var content = await response.Content.ReadAsStringAsync();
            var envelope = string.IsNullOrWhiteSpace(content)
                ? null
                : JsonSerializer.Deserialize<ApiResponse<JsonElement>>(content, ServiceDefaultsExtensions.JsonOptions);

            return response.IsSuccessStatusCode && envelope is { Success: true }
                ? Result<T>.Ok(envelope.Data.Deserialize<T>(ServiceDefaultsExtensions.JsonOptions)!)
                : Result<T>.Fail($"{serviceName}: {envelope?.Message ?? $"HTTP {(int)response.StatusCode}"}");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new ExternalServiceUnavailableException(serviceName, ex);
        }
    }
}
