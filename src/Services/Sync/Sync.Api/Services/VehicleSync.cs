using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Sync.Api.Data;

namespace Sync.Api.Services;

/// <summary>
/// Copies every Manufacturer vehicle into this service's database, batch by batch, always from the first id.
/// Deliberately naive: see docs/technical/known-problems.md.
/// </summary>
public class VehicleSync
{
    private readonly SyncDbContext _db;
    private readonly ManufacturerClient _manufacturer;
    private readonly SyncSwitch _switch;
    private readonly SyncOptions _options;
    private readonly ILogger<VehicleSync> _logger;

    public VehicleSync(SyncDbContext db, ManufacturerClient manufacturer, SyncSwitch syncSwitch, IOptions<SyncOptions> options, ILogger<VehicleSync> logger)
    {
        _db = db;
        _manufacturer = manufacturer;
        _switch = syncSwitch;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<SyncRun> RunAsync(SyncTrigger trigger)
    {
        var stopToken = _switch.StopToken;
        var run = new SyncRun { Trigger = trigger, Status = SyncRunStatus.Running, StartedAt = DateTime.UtcNow };
        _db.SyncRuns.Add(run);
        await _db.SaveChangesAsync();

        try
        {
            await CopyAllAsync(run, stopToken);
            run.Status = stopToken.IsCancellationRequested ? SyncRunStatus.Stopped : SyncRunStatus.Succeeded;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Sync {RunId} failed", run.Id);
            run.Status = SyncRunStatus.Failed;
            var message = ex is DbUpdateException ? ex.GetBaseException().Message : ex.Message;
            run.Error = message.Length > 1000 ? message[..1000] : message;

            // Forget the batch that couldn't be saved, or saving the run would try it again.
            _db.ChangeTracker.Clear();
            _db.SyncRuns.Update(run);
        }

        run.FinishedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        _logger.LogInformation("{Trigger} sync {RunId} {Status}: {VehiclesRead} vehicles", trigger, run.Id, run.Status, run.VehiclesRead);
        return run;
    }

    private async Task CopyAllAsync(SyncRun run, CancellationToken stopToken)
    {
        var lastId = 0;
        while (!stopToken.IsCancellationRequested)
        {
            var page = await _manufacturer.GetVehiclesAsync(lastId, _options.BatchSize);
            if (page.IsFailure)
            {
                throw new InvalidOperationException(page.Error);
            }

            if (page.Value.Count == 0)
            {
                return;
            }

            await SaveBatchAsync(page.Value);

            lastId = page.Value[^1].Id;
            run.VehiclesRead += page.Value.Count;
            await _db.SaveChangesAsync();
        }
    }

    private async Task SaveBatchAsync(List<SyncedVehicle> vehicles)
    {
        var ids = vehicles.Select(v => v.Id).ToList();
        var copies = await _db.SyncedVehicles.Where(v => ids.Contains(v.Id)).ToDictionaryAsync(v => v.Id);

        foreach (var vehicle in vehicles)
        {
            vehicle.SyncedAt = DateTime.UtcNow;

            if (copies.TryGetValue(vehicle.Id, out var copy))
            {
                _db.Entry(copy).CurrentValues.SetValues(vehicle);
            }
            else
            {
                _db.SyncedVehicles.Add(vehicle);
            }
        }
    }
}
