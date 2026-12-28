namespace LoadTest.Api.Services;

/// <summary>Asks whether an API answers. Any HTTP answer counts, a 401 too: it proves the API is up.</summary>
public sealed class ApiProbe
{
    public const string HttpClientName = "probe";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;

    public ApiProbe(IHttpClientFactory httpClientFactory, IConfiguration configuration)
    {
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
    }

    /// <summary>The services that don't answer, asked again every second until <paramref name="wait"/> is over.</summary>
    public async Task<IReadOnlyList<StackService>> FindSilentAsync(IReadOnlyList<StackService> services, TimeSpan wait)
    {
        var deadline = DateTime.UtcNow + wait;
        while (true)
        {
            var answers = await Task.WhenAll(services.Select(AnswersAsync));
            services = services.Where((_, i) => !answers[i]).ToList();
            if (services.Count == 0 || DateTime.UtcNow >= deadline)
            {
                return services;
            }

            await Task.Delay(TimeSpan.FromSeconds(1));
        }
    }

    private async Task<bool> AnswersAsync(StackService service)
    {
        var url = _configuration[$"Services:{service.DisplayName}:BaseUrl"]
            ?? throw new InvalidOperationException($"Services:{service.DisplayName}:BaseUrl is not configured.");
        try
        {
            using var response = await _httpClientFactory.CreateClient(HttpClientName).GetAsync(url);
            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return false;
        }
    }
}
