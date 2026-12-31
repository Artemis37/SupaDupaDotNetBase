using System.Net;
using Agency.Infrastructure.Data;
using Identity.Infrastructure.Data;
using IntegrationTests.Infrastructure;
using Manufacturer.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Payment.Api.Data;
using Sales.Api.Data;
using Shared.Application.Security;
using Shared.Infrastructure.Sharding;
using Sync.Api.Data;

namespace IntegrationTests;

/// <summary>On SQLite, so without the SQL that production uses (see <see cref="Shared.Infrastructure.Data.DatabaseWipe"/>).</summary>
[TestFixture]
public class WipeTests
{
    private const string WipePassword = TestPlatform.WipePassword;

    private TestPlatform _platform;

    [SetUp]
    public void SetUp() => _platform = new TestPlatform();

    [TearDown]
    public async Task TearDown() => await _platform.DisposeAsync();

    // @BR-main-control-001 @ADR-main-control-001
    [Test]
    public async Task Wipe_empties_every_service_and_every_agency_shard()
    {
        await FillEveryDatabaseAsync();
        var before = await CountRowsAsync();
        Assert.That(before.Where(t => t.Value == 0).Select(t => t.Key), Is.Empty, "a table without rows proves nothing");

        foreach (var (service, client) in Services(await _platform.LoginAsAdminAsync()))
        {
            var wipe = await client.PostAsync<object>("api/wipe", new { password = WipePassword });
            Assert.That(wipe.StatusCode, Is.EqualTo(HttpStatusCode.OK), $"{service}: {wipe.Message}");
        }

        Assert.That((await CountRowsAsync()).Where(t => t.Value != 0), Is.Empty);

        // Everything works again right away, without a restart.
        await FillEveryDatabaseAsync();
    }

    // @BR-main-control-002 @ADR-main-control-003
    [TestCase("wrong", "The wipe password is wrong. Nothing was deleted.")]
    [TestCase("wipe-test-1", "The wipe password is wrong. Nothing was deleted.")]
    [TestCase("", "Validation failed")]
    public async Task Wipe_without_the_right_password_deletes_nothing(string password, string message)
    {
        await FillEveryDatabaseAsync();
        var before = await CountRowsAsync();

        foreach (var (service, client) in Services(await _platform.LoginAsAdminAsync()))
        {
            var wipe = await client.PostAsync<object>("api/wipe", new { password });
            Assert.That(wipe.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), service);
            Assert.That(wipe.Message, Is.EqualTo(message), service);
        }

        Assert.That(await CountRowsAsync(), Is.EqualTo(before));
    }

    // @BR-main-control-002 @ADR-main-control-003
    [Test]
    public async Task A_service_without_a_wipe_password_in_its_settings_refuses_every_wipe()
    {
        await using var withoutPassword = _platform.PaymentApi.WithWebHostBuilder(builder => builder.UseSetting("WipePassword", ""));
        var client = new ApiClient(withoutPassword.CreateClient(), await _platform.LoginAsAdminAsync());

        var wipe = await client.PostAsync<object>("api/wipe", new { password = WipePassword });

        Assert.That(wipe.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(wipe.Message, Is.EqualTo("This service has no wipe password in its settings. Nothing was deleted."));
    }

    // @BR-main-control-004
    [Test]
    public async Task Only_admin_can_wipe()
    {
        var manufacturer = await _platform.CreateManufacturerAsync();
        var agency = await _platform.CreateAgencyAsync();

        foreach (var (token, expected) in new[]
                 {
                     (manufacturer.Token, HttpStatusCode.Forbidden),
                     (agency.Token, HttpStatusCode.Forbidden),
                     (null, HttpStatusCode.Unauthorized)
                 })
        {
            foreach (var (service, client) in Services(token))
            {
                var wipe = await client.PostAsync<object>("api/wipe", new { password = WipePassword });
                Assert.That(wipe.StatusCode, Is.EqualTo(expected), service);
            }
        }
    }

    private IEnumerable<(string Service, ApiClient Client)> Services(string? token) =>
    [
        ("Identity", _platform.Identity(token)),
        ("Manufacturer", _platform.Manufacturer(token)),
        ("Agency", _platform.Agency(token)),
        ("Sales", _platform.Sales(token)),
        ("Payment", _platform.Payments(token)),
        ("Sync", _platform.SyncService(token))
    ];

    /// <summary>One sale for an agency on each shard, and a sync: that puts at least one row in every table.</summary>
    private async Task FillEveryDatabaseAsync()
    {
        var manufacturer = await _platform.CreateManufacturerAsync();
        var shards = _platform.AgencyApi.Services.GetRequiredService<IShardResolver>();
        var filled = new HashSet<string>();

        while (filled.Count < shards.AllShards.Count)
        {
            var agency = await _platform.CreateAgencyAsync();
            if (!filled.Add(shards.Resolve(agency.TenantId).Name)) continue;

            var stock = await _platform.AddStockAsync(manufacturer, vehicleCount: 1);
            var client = _platform.Agency(agency.Token);
            var import = await client.PostAsync<Agency.Application.Dtos.ImportResultDto>("api/imports", new { vehicleIds = stock.VehicleIds });
            Assert.That(import.StatusCode, Is.EqualTo(HttpStatusCode.OK), import.Message);
            var customer = await client.PostAsync<int>("api/customers", new { fullName = "Jane Buyer" });
            Assert.That(customer.StatusCode, Is.EqualTo(HttpStatusCode.OK), customer.Message);
            var order = await _platform.Sales(agency.Token).PostAsync<Order>("api/orders",
                new { importedVehicleId = import.Data.Vehicles[0].Id, customerId = customer.Data, amount = 30_000m });
            Assert.That(order.StatusCode, Is.EqualTo(HttpStatusCode.OK), order.Message);
        }

        var sync = await _platform.SyncService(await _platform.LoginAsAdminAsync()).PostAsync<SyncRun>("api/sync/run", new { });
        Assert.That(sync.Data.Status, Is.EqualTo(SyncRunStatus.Succeeded), sync.Data.Error);
    }

    /// <summary>The rows of every table, straight from the databases: soft-deleted ones and those of all agencies too.</summary>
    private async Task<Dictionary<string, int>> CountRowsAsync()
    {
        var counts = new Dictionary<string, int>();
        await CountAsync<AccountDbContext>(_platform.IdentityApi.Services);
        await CountAsync<ManufacturerDbContext>(_platform.ManufacturerApi.Services);
        await CountAsync<SalesDbContext>(_platform.SalesApi.Services);
        await CountAsync<PaymentDbContext>(_platform.PaymentApi.Services);
        await CountAsync<SyncDbContext>(_platform.SyncApi.Services);

        var factory = _platform.AgencyApi.Services.GetRequiredService<AgencyDbContextFactory>();
        foreach (var shard in _platform.AgencyApi.Services.GetRequiredService<IShardResolver>().AllShards)
        {
            await using var db = factory.Create(shard, AnonymousCurrentUser.Instance);
            await CountTablesAsync(shard.Name, db);
        }

        return counts;

        async Task CountAsync<TContext>(IServiceProvider services) where TContext : DbContext
        {
            using var scope = services.CreateScope();
            await CountTablesAsync(typeof(TContext).Name, scope.ServiceProvider.GetRequiredService<TContext>());
        }

        async Task CountTablesAsync(string database, DbContext db)
        {
            foreach (var table in db.Model.GetEntityTypes().Select(e => e.GetTableName()!).Distinct())
            {
                var count = $"SELECT COUNT(*) AS Value FROM \"{table}\"";
                counts[$"{database}.{table}"] = await db.Database.SqlQueryRaw<int>(count).SingleAsync();
            }
        }
    }
}
