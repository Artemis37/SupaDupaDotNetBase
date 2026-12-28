using System.Net;
using IntegrationTests.Infrastructure;
using Manufacturer.Application.Dtos;
using Shared.Application.Models;

namespace IntegrationTests;

[TestFixture]
public class MockDataTests
{
    private TestPlatform _platform;

    [SetUp]
    public void SetUp() => _platform = new TestPlatform();

    [TearDown]
    public async Task TearDown() => await _platform.DisposeAsync();

    [Test]
    public async Task Admin_adds_mock_vehicles_that_agencies_can_buy()
    {
        var admin = _platform.Manufacturer(await _platform.LoginAsAdminAsync());

        // Twice: the second call must reuse the mock manufacturer instead of failing on it.
        foreach (var count in new[] { 10, 15 })
        {
            var created = await admin.PostAsync<int>("api/mock-data/vehicles", new { count });
            Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.OK), created.Message);
            Assert.That(created.Data, Is.EqualTo(count));
        }

        var catalog = await admin.GetAsync<PagedResult<CatalogItemDto>>("api/catalog?pageSize=100");
        Assert.That(catalog.Data.Items.Sum(i => i.AvailableCount), Is.EqualTo(25));
    }

    [Test]
    public async Task Vehicle_feed_returns_every_manufacturers_vehicles_in_pages()
    {
        var acme = await _platform.CreateManufacturerAsync("Acme Motors");
        var acmeStock = await _platform.AddStockAsync(acme, vehicleCount: 2, price: 30_000m);
        var bolt = await _platform.CreateManufacturerAsync("Bolt Motors");
        var boltStock = await _platform.AddStockAsync(bolt, vehicleCount: 1);
        var admin = _platform.Manufacturer(await _platform.LoginAsAdminAsync());

        var first = await admin.GetAsync<List<VehicleFeedItemDto>>("api/vehicle-feed?afterId=0&take=2");
        Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.OK), first.Message);
        Assert.That(first.Data.Select(v => v.Id), Is.EqualTo(acmeStock.VehicleIds));
        Assert.That(first.Data[0].ManufacturerName, Is.EqualTo("Acme Motors"));
        Assert.That(first.Data[0].Price, Is.EqualTo(30_000m));

        var second = await admin.GetAsync<List<VehicleFeedItemDto>>($"api/vehicle-feed?afterId={first.Data[^1].Id}&take=2");
        Assert.That(second.Data.Select(v => v.Id), Is.EqualTo(boltStock.VehicleIds));
    }

    [Test]
    public async Task Only_admin_adds_mock_vehicles()
    {
        var manufacturer = await _platform.CreateManufacturerAsync();

        var response = await _platform.Manufacturer(manufacturer.Token).PostAsync<int>("api/mock-data/vehicles", new { count = 1 });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }
}
