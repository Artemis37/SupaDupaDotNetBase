using Shared.Web.Http;

namespace LoadTest.Api.Services;

public sealed record SyncRunInfo(DateTime StartedAt, DateTime? FinishedAt);

public sealed record SyncStatusInfo(IReadOnlyList<SyncRunInfo> RecentRuns);

/// <summary>Asks the Sync service whether a vehicle sync ran during a load test.</summary>
public sealed class SyncCheck
{
    public const string HttpClientName = "sync";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<SyncCheck> _logger;

    public SyncCheck(IHttpClientFactory httpClientFactory, ILogger<SyncCheck> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    // @BR-admin-load-test-026
    public async Task<SyncRan> RanBetweenAsync(DateTime start, DateTime end)
    {
        try
        {
            var status = await _httpClientFactory.CreateClient(HttpClientName).CallAsync<SyncStatusInfo>("Sync", HttpMethod.Get, "api/sync");
            return status.IsFailure ? SyncRan.Unknown : Judge(status.Value.RecentRuns, start, end);
        }
        catch (Exception ex)
        {
            // Whatever went wrong: a load test must end, with or without this answer.
            _logger.LogWarning(ex, "Could not ask Sync whether a sync ran");
            return SyncRan.Unknown;
        }
    }

    public static SyncRan Judge(IReadOnlyList<SyncRunInfo> runs, DateTime start, DateTime end)
    {
        if (runs.Any(r => r.StartedAt <= end && (r.FinishedAt >= start || (r.FinishedAt == null && r.StartedAt >= start))))
        {
            return SyncRan.Yes;
        }

        // Unfinished and older than the test: still busy, or stuck because Sync was restarted (known problem 15).
        // A later sync shows that it is stuck. Without one, nobody can tell.
        var latest = runs.MaxBy(r => r.StartedAt);
        return latest != null && latest.FinishedAt == null && latest.StartedAt < start ? SyncRan.Unknown : SyncRan.No;
    }
}
