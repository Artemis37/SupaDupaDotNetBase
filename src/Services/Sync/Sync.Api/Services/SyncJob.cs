using Microsoft.Extensions.Options;
using Sync.Api.Data;

namespace Sync.Api.Services;

/// <summary>On/off switch of the sync. Kept in memory: a restart goes back to <see cref="SyncOptions.Enabled"/>.</summary>
public class SyncSwitch
{
    private volatile CancellationTokenSource _stop = new();

    public SyncSwitch(IOptions<SyncOptions> options)
    {
        Enabled = options.Value.Enabled;
    }

    public bool Enabled { get; private set; }

    /// <summary>When the job wakes up next, on or off.</summary>
    public DateTime? NextTickAt { get; set; }

    /// <summary>Cancelled by the next <see cref="Stop"/>. A sync takes it when it begins.</summary>
    public CancellationToken StopToken => _stop.Token;

    public void Start() => Enabled = true;

    /// <summary>Turns the schedule off and ends the syncs in progress, manual ones too.</summary>
    public void Stop()
    {
        Enabled = false;

        var current = _stop;
        _stop = new CancellationTokenSource();
        current.Cancel();
    }
}

/// <summary>Syncs once per <see cref="SyncOptions.Interval"/> while the switch is on.</summary>
public class SyncJob : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly SyncSwitch _switch;
    private readonly SyncOptions _options;
    private readonly ILogger<SyncJob> _logger;

    public SyncJob(IServiceScopeFactory scopeFactory, SyncSwitch syncSwitch, IOptions<SyncOptions> options, ILogger<SyncJob> logger)
    {
        _scopeFactory = scopeFactory;
        _switch = syncSwitch;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (true)
        {
            _switch.NextTickAt = DateTime.UtcNow + _options.Interval;
            await Task.Delay(_options.Interval, stoppingToken);

            if (!_switch.Enabled)
            {
                continue;
            }

            try
            {
                using var scope = _scopeFactory.CreateScope();
                await scope.ServiceProvider.GetRequiredService<VehicleSync>().RunAsync(SyncTrigger.Schedule);
            }
            catch (Exception ex)
            {
                // Only reached when the run itself can't be saved. Uncaught, it would shut the whole service down.
                _logger.LogError(ex, "Scheduled sync failed");
            }
        }
    }
}
