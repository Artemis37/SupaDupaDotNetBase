using Microsoft.Extensions.Options;

namespace LoadTest.Api.Services;

/// <summary>Follows the running load test in the background.</summary>
public sealed class LoadTestMonitor : BackgroundService
{
    private readonly LoadTestRunner _runner;
    private readonly TimeSpan _interval;
    private readonly ILogger<LoadTestMonitor> _logger;

    public LoadTestMonitor(LoadTestRunner runner, IOptions<LoadTestOptions> options, ILogger<LoadTestMonitor> logger)
    {
        _runner = runner;
        _interval = options.Value.MonitorInterval;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await _runner.MonitorAsync();
            }
            catch (Exception ex)
            {
                // Docker may be briefly unavailable. The next tick looks again.
                _logger.LogWarning(ex, "Could not check the running load test");
            }
        }
    }
}
