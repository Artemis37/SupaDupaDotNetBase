using System.Net;
using IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shared.Application.Models;
using Shared.Application.Security;
using Shared.Web.Security;
using Sync.Api.Controllers;
using Sync.Api.Data;

namespace IntegrationTests;

[TestFixture]
public class SyncTests
{
    [Test]
    public async Task Manual_sync_copies_new_and_changed_vehicles()
    {
        await using var platform = new TestPlatform();
        var manufacturer = await platform.CreateManufacturerAsync("Acme Motors");
        var stock = await platform.AddStockAsync(manufacturer, vehicleCount: 5);
        var sync = platform.SyncService(await platform.LoginAsAdminAsync());

        var first = await sync.PostAsync<SyncRun>("api/sync/run", new { });
        Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.OK), first.Message);
        Assert.That(first.Data.Status, Is.EqualTo(SyncRunStatus.Succeeded), first.Data.Error);
        Assert.That(first.Data.Trigger, Is.EqualTo(SyncTrigger.Manual));
        Assert.That(first.Data.VehiclesRead, Is.EqualTo(5));

        await platform.Manufacturer(manufacturer.Token).PutAsync<object>(
            $"api/vehicles/{stock.VehicleIds[3]}", new { vin = TestPlatform.UniqueVin(), color = "Purple" });
        await sync.PostAsync<SyncRun>("api/sync/run", new { });

        var copies = await sync.GetAsync<PagedResult<SyncedVehicle>>("api/vehicles?pageSize=100");
        Assert.That(copies.Data.Items.Select(v => v.Id), Is.EqualTo(stock.VehicleIds));
        Assert.That(copies.Data.Items[3].Color, Is.EqualTo("Purple"));
        Assert.That(copies.Data.Items[0].ManufacturerName, Is.EqualTo("Acme Motors"));
    }

    /// <summary>LoadTest reads the status this way. Controlling the sync stays with the admin.</summary>
    [Test]
    public async Task A_service_can_read_the_status_but_not_control_the_sync()
    {
        await using var platform = new TestPlatform();
        var jwt = platform.SyncApi.Services.GetRequiredService<IOptions<JwtSettings>>();
        using var service = new HttpClient(new ServiceTokenHandler(jwt) { InnerHandler = platform.SyncApi.Server.CreateHandler() })
        {
            BaseAddress = new Uri("http://sync.test")
        };

        Assert.That((await service.GetAsync("api/sync")).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        foreach (var action in new[] { "run", "start", "stop" })
        {
            Assert.That((await service.PostAsync($"api/sync/{action}", null)).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden), action);
        }
    }

    [Test]
    public async Task Sync_during_a_manufacturer_outage_is_recorded_as_failed()
    {
        await using var platform = new TestPlatform();
        var sync = platform.SyncService(await platform.LoginAsAdminAsync());
        platform.ManufacturerOutage.IsDown = true;

        var run = await sync.PostAsync<SyncRun>("api/sync/run", new { });

        Assert.That(run.StatusCode, Is.EqualTo(HttpStatusCode.OK), run.Message);
        Assert.That(run.Data.Status, Is.EqualTo(SyncRunStatus.Failed));
        Assert.That(run.Data.Error, Does.Contain("Manufacturer"));

        var status = await sync.GetAsync<SyncStatusDto>("api/sync");
        Assert.That(status.Data.RecentRuns.Single().Status, Is.EqualTo(SyncRunStatus.Failed));
    }

    [Test]
    public async Task Scheduled_sync_runs_on_the_interval_until_an_admin_stops_it()
    {
        await using var platform = new TestPlatform(syncInterval: "00:00:01");
        var manufacturer = await platform.CreateManufacturerAsync();
        await platform.AddStockAsync(manufacturer, vehicleCount: 3);
        var sync = platform.SyncService(await platform.LoginAsAdminAsync());

        Assert.That(
            async () => (await GetStatusAsync(sync)).RecentRuns.Count(r => r is { Trigger: SyncTrigger.Schedule, Status: SyncRunStatus.Succeeded }),
            Is.GreaterThanOrEqualTo(2).After(15_000, 200));
        var running = await GetStatusAsync(sync);
        Assert.That(running.Enabled, Is.True);
        Assert.That(running.Interval, Is.EqualTo(TimeSpan.FromSeconds(1)));
        Assert.That(running.VehicleCount, Is.EqualTo(3));

        await sync.PostAsync<object>("api/sync/stop", new { });
        await Task.Delay(500); // A run that had already started may still finish.
        var stopped = await GetStatusAsync(sync);
        Assert.That(stopped.Enabled, Is.False);
        Assert.That(stopped.NextRunAt, Is.Null);
        await Task.Delay(2_500);
        Assert.That((await GetStatusAsync(sync)).RecentRuns[0].Id, Is.EqualTo(stopped.RecentRuns[0].Id), "synced while stopped");

        // The manual sync still works while the job is stopped.
        var manual = await sync.PostAsync<SyncRun>("api/sync/run", new { });
        Assert.That(manual.Data.Status, Is.EqualTo(SyncRunStatus.Succeeded), manual.Data.Error);

        await sync.PostAsync<object>("api/sync/start", new { });
        Assert.That(
            async () => (await GetStatusAsync(sync)).RecentRuns[0].Id,
            Is.GreaterThan(manual.Data.Id).After(10_000, 200));
    }

    [Test]
    public async Task Stop_ends_a_sync_in_progress_after_its_current_batch()
    {
        await using var platform = new TestPlatform();
        var admin = await platform.LoginAsAdminAsync();
        await platform.Manufacturer(admin).PostAsync<int>("api/mock-data/vehicles", new { count = 1_000 });
        var sync = platform.SyncService(admin);

        var run = sync.PostAsync<SyncRun>("api/sync/run", new { });
        Assert.That(async () => (await GetStatusAsync(sync)).VehicleCount, Is.GreaterThan(0).After(10_000, 20));
        await sync.PostAsync<object>("api/sync/stop", new { });

        var result = await run;
        Assert.That(result.Data.Status, Is.EqualTo(SyncRunStatus.Stopped), result.Data.Error);
        Assert.That(result.Data.VehiclesRead, Is.GreaterThan(0).And.LessThan(1_000));
        Assert.That((await GetStatusAsync(sync)).VehicleCount, Is.EqualTo(result.Data.VehiclesRead));
    }

    [Test]
    public async Task Only_admin_controls_the_sync()
    {
        await using var platform = new TestPlatform();
        var agency = await platform.CreateAgencyAsync();
        var sync = platform.SyncService(agency.Token);

        foreach (var action in new[] { "run", "start", "stop" })
        {
            var response = await sync.PostAsync<object>($"api/sync/{action}", new { });
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden), action);
        }
    }

    private static async Task<SyncStatusDto> GetStatusAsync(ApiClient sync) =>
        (await sync.GetAsync<SyncStatusDto>("api/sync")).Data;
}
