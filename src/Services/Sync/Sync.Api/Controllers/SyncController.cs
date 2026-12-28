using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Shared.Application.Models;
using Shared.Application.Security;
using Shared.Web.Controllers;
using Sync.Api.Data;
using Sync.Api.Services;

namespace Sync.Api.Controllers;

public class SyncStatusDto
{
    /// <summary>Whether the scheduled job is on.</summary>
    public bool Enabled { get; set; }
    public TimeSpan Interval { get; set; }
    public DateTime? NextRunAt { get; set; }
    public int VehicleCount { get; set; }
    public List<SyncRun> RecentRuns { get; set; } = new();
}

[Route("api/sync")]
[Authorize(Roles = $"{Roles.Admin},{Roles.Service}")]
public class SyncController : ApiControllerBase
{
    private readonly VehicleSync _vehicleSync;
    private readonly SyncSwitch _switch;
    private readonly SyncDbContext _db;
    private readonly SyncOptions _options;

    public SyncController(VehicleSync vehicleSync, SyncSwitch syncSwitch, SyncDbContext db, IOptions<SyncOptions> options)
    {
        _vehicleSync = vehicleSync;
        _switch = syncSwitch;
        _db = db;
        _options = options.Value;
    }

    /// <summary>Also read by the LoadTest service, to tell whether a sync ran during a load test.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<SyncStatusDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetStatus()
    {
        return Success(new SyncStatusDto
        {
            Enabled = _switch.Enabled,
            Interval = _options.Interval,
            NextRunAt = _switch.Enabled ? _switch.NextTickAt : null,
            VehicleCount = await _db.SyncedVehicles.CountAsync(),
            RecentRuns = await _db.SyncRuns.AsNoTracking().OrderByDescending(r => r.Id).Take(10).ToListAsync()
        }, "Sync status retrieved successfully");
    }

    /// <summary>Syncs now and answers when the sync has ended, whether or not the scheduled job is on.</summary>
    [HttpPost("run")]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType(typeof(ApiResponse<SyncRun>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Run()
    {
        var run = await _vehicleSync.RunAsync(SyncTrigger.Manual);
        return Success(run, $"Sync {run.Status.ToString().ToLowerInvariant()}");
    }

    /// <summary>Turns the scheduled job on. The next sync starts at the next interval.</summary>
    [HttpPost("start")]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    public IActionResult Start()
    {
        _switch.Start();
        return Success(true, "Scheduled sync started");
    }

    /// <summary>Turns the scheduled job off. A sync in progress ends after its current batch.</summary>
    [HttpPost("stop")]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    public IActionResult Stop()
    {
        _switch.Stop();
        return Success(true, "Scheduled sync stopped");
    }
}
