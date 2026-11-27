using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Shared.Application.Models;

namespace IntegrationTests.Infrastructure;

public sealed record ApiResult<T>(HttpStatusCode StatusCode, ApiResponse<T>? Body)
{
    public T Data => Body is { Data: { } data }
        ? data
        : throw new AssertionException($"Expected data but got {(int)StatusCode}: {Body?.Message}");

    public string? Message => Body?.Message;

    public string? ErrorCode => Body?.ErrorCode;
}

/// <summary>Small JSON client for one service, optionally authenticated with a bearer token.</summary>
public sealed class ApiClient
{
    public static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    private readonly HttpClient _httpClient;

    public ApiClient(HttpClient httpClient, string? token = null)
    {
        _httpClient = httpClient;
        Token = token;
    }

    public string? Token { get; }

    public ApiClient WithToken(string? token) => new(_httpClient, token);

    public Task<ApiResult<T>> GetAsync<T>(string url) => SendAsync<T>(HttpMethod.Get, url, null);

    public Task<ApiResult<T>> PostAsync<T>(string url, object body) => SendAsync<T>(HttpMethod.Post, url, body);

    public Task<ApiResult<T>> PutAsync<T>(string url, object body) => SendAsync<T>(HttpMethod.Put, url, body);

    public Task<ApiResult<T>> DeleteAsync<T>(string url) => SendAsync<T>(HttpMethod.Delete, url, null);

    private async Task<ApiResult<T>> SendAsync<T>(HttpMethod method, string url, object? body)
    {
        using var request = new HttpRequestMessage(method, url);

        if (Token != null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        }

        if (body != null)
        {
            request.Content = JsonContent.Create(body, options: JsonOptions);
        }

        using var response = await _httpClient.SendAsync(request);
        var content = await response.Content.ReadAsStringAsync();

        return new ApiResult<T>(response.StatusCode, Parse<T>(content));
    }

    /// <summary>Error responses carry <c>"data": null</c>, which cannot be read into value types such as int.</summary>
    private static ApiResponse<T>? Parse<T>(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return null;
        }

        var raw = JsonSerializer.Deserialize<ApiResponse<JsonElement>>(content, JsonOptions);
        if (raw == null)
        {
            return null;
        }

        return new ApiResponse<T>
        {
            Success = raw.Success,
            Message = raw.Message,
            ErrorCode = raw.ErrorCode,
            Timestamp = raw.Timestamp,
            ValidationErrors = raw.ValidationErrors,
            Data = raw.Data.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined
                ? default
                : raw.Data.Deserialize<T>(JsonOptions)
        };
    }

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }
}
