using System.Net;
using Identity.Domain.Enums;
using IntegrationTests.Infrastructure;
using Manufacturer.Application.Dtos;
using Manufacturer.Domain.Enums;
using Shared.Application.Constants;
using Shared.Application.Models;

namespace IntegrationTests;

[TestFixture]
public class ManufacturerTests
{
    private TestPlatform _platform;

    [OneTimeSetUp]
    public void OneTimeSetUp() => _platform = new TestPlatform();

    [OneTimeTearDown]
    public async Task OneTimeTearDown() => await _platform.DisposeAsync();

    [Test]
    public async Task Manufacturer_manages_models_variants_and_vehicle_stock()
    {
        var manufacturer = await _platform.CreateManufacturerAsync("Acme Motors");
        var client = _platform.Manufacturer(manufacturer.Token);

        var me = await client.GetAsync<ManufacturerDto>("api/manufacturers/me");
        Assert.That(me.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(me.Data.Id, Is.EqualTo(manufacturer.TenantId));
        Assert.That(me.Data.Name, Is.EqualTo("Acme Motors"));

        var stock = await _platform.AddStockAsync(manufacturer, vehicleCount: 3, price: 30_000m);

        var models = await client.GetAsync<List<VehicleModelDto>>("api/models");
        var model = models.Data.Single(m => m.Id == stock.ModelId);
        Assert.That(model.Type, Is.EqualTo(VehicleType.Car));
        Assert.That(model.Variants.Single().Price, Is.EqualTo(30_000m));
        Assert.That(model.Variants.Single().AvailableCount, Is.EqualTo(3));

        var vehicles = await client.GetAsync<PagedResult<VehicleDto>>($"api/vehicles?variantId={stock.VariantId}");
        Assert.That(vehicles.Data.TotalCount, Is.EqualTo(3));
        Assert.That(vehicles.Data.Items.All(v => v.Status == VehicleStatus.Available && v.ModelId == stock.ModelId), Is.True);

        var vehicleId = stock.VehicleIds[0];
        var newVin = TestPlatform.UniqueVin();
        var update = await client.PutAsync<object>($"api/vehicles/{vehicleId}", new { vin = newVin, color = "Blue" });
        Assert.That(update.StatusCode, Is.EqualTo(HttpStatusCode.OK), update.Message);

        var updated = await client.GetAsync<PagedResult<VehicleDto>>($"api/vehicles?searchText={newVin}");
        Assert.That(updated.Data.Items.Single().Color, Is.EqualTo("Blue"));

        var delete = await client.DeleteAsync<object>($"api/vehicles/{stock.VehicleIds[1]}");
        Assert.That(delete.StatusCode, Is.EqualTo(HttpStatusCode.OK), delete.Message);

        Assert.That(await _platform.GetAvailableCountAsync(manufacturer, stock.VariantId), Is.EqualTo(2));
    }

    [Test]
    public async Task Management_endpoints_require_the_manufacturer_role()
    {
        var agency = await _platform.RegisterAsync(AccountRole.Agency);

        var asAgency = await _platform.Manufacturer(agency.Token).PostAsync<object>("api/models", new { name = "X", type = VehicleType.Car });
        var anonymous = await _platform.Manufacturer().PostAsync<object>("api/models", new { name = "X", type = VehicleType.Car });

        Assert.That(asAgency.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(asAgency.ErrorCode, Is.EqualTo(ErrorCodes.FORBIDDEN));
        Assert.That(anonymous.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task Creating_a_model_requires_a_manufacturer_profile()
    {
        var account = await _platform.RegisterAsync(AccountRole.Manufacturer);

        var result = await _platform.Manufacturer(account.Token).PostAsync<int>("api/models", new { name = "Roadster", type = VehicleType.Car });

        Assert.That(result.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(result.Message, Is.EqualTo("Manufacturer profile not found. Create it first"));
    }

    [Test]
    public async Task Manufacturers_cannot_change_each_others_stock()
    {
        var owner = await _platform.CreateManufacturerAsync();
        var other = await _platform.CreateManufacturerAsync();
        var stock = await _platform.AddStockAsync(owner, vehicleCount: 1);
        var otherClient = _platform.Manufacturer(other.Token);

        var update = await otherClient.PutAsync<object>($"api/vehicles/{stock.VehicleIds[0]}", new { vin = TestPlatform.UniqueVin(), color = "Blue" });
        var addVehicle = await otherClient.PostAsync<int>("api/vehicles", new { variantId = stock.VariantId, vin = TestPlatform.UniqueVin(), color = "Red" });
        var addVariant = await otherClient.PostAsync<int>($"api/models/{stock.ModelId}/variants", new { name = "Hack", price = 1 });
        var otherVehicles = await otherClient.GetAsync<PagedResult<VehicleDto>>("api/vehicles");

        Assert.That(update.Message, Is.EqualTo("Unauthorized to update this vehicle"));
        Assert.That(addVehicle.Message, Is.EqualTo("Unauthorized to add vehicles to this variant"));
        Assert.That(addVariant.Message, Is.EqualTo("Unauthorized to add variants to this model"));
        Assert.That(otherVehicles.Data.TotalCount, Is.EqualTo(0));
        Assert.That(await _platform.GetAvailableCountAsync(owner, stock.VariantId), Is.EqualTo(1));
    }

    [Test]
    public async Task Duplicate_vins_are_rejected()
    {
        var manufacturer = await _platform.CreateManufacturerAsync();
        var stock = await _platform.AddStockAsync(manufacturer, vehicleCount: 1);
        var client = _platform.Manufacturer(manufacturer.Token);
        var existing = await client.GetAsync<PagedResult<VehicleDto>>($"api/vehicles?variantId={stock.VariantId}");

        var duplicate = await client.PostAsync<int>("api/vehicles", new { variantId = stock.VariantId, vin = existing.Data.Items[0].Vin, color = "Red" });
        var invalid = await client.PostAsync<int>("api/vehicles", new { variantId = stock.VariantId, vin = "SHORT", color = "Red" });

        Assert.That(duplicate.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(duplicate.Message, Does.Contain("already exists"));
        Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(invalid.ErrorCode, Is.EqualTo(ErrorCodes.VALIDATION_FAILED));
    }

    [Test]
    public async Task Buy_request_by_quantity_sells_units_and_reduces_stock()
    {
        var manufacturer = await _platform.CreateManufacturerAsync("Buy Motors");
        var agency = await _platform.RegisterAsync(AccountRole.Agency);
        var stock = await _platform.AddStockAsync(manufacturer, vehicleCount: 3, price: 10_000m);

        var buy = await _platform.Manufacturer(agency.Token).PostAsync<BuyRequestDto>("api/buy-requests", new { variantId = stock.VariantId, quantity = 2 });

        Assert.That(buy.StatusCode, Is.EqualTo(HttpStatusCode.OK), buy.Message);
        Assert.That(buy.Data.Status, Is.EqualTo(BuyRequestStatus.Accepted));
        Assert.That(buy.Data.AgencyId, Is.EqualTo(agency.TenantId));
        Assert.That(buy.Data.ManufacturerId, Is.EqualTo(manufacturer.TenantId));
        Assert.That(buy.Data.ManufacturerName, Is.EqualTo("Buy Motors"));
        Assert.That(buy.Data.TotalAmount, Is.EqualTo(20_000m));
        Assert.That(buy.Data.Vehicles, Has.Count.EqualTo(2));
        Assert.That(buy.Data.Vehicles.All(v => v.VariantId == stock.VariantId && v.ModelId == stock.ModelId && v.UnitPrice == 10_000m), Is.True);

        Assert.That(await _platform.GetAvailableCountAsync(manufacturer, stock.VariantId), Is.EqualTo(1));

        var manufacturerClient = _platform.Manufacturer(manufacturer.Token);
        var sold = await manufacturerClient.GetAsync<PagedResult<VehicleDto>>($"api/vehicles?variantId={stock.VariantId}&status=Sold");
        Assert.That(sold.Data.Items.Select(v => v.Id), Is.EquivalentTo(buy.Data.Vehicles.Select(v => v.VehicleId)));
        Assert.That(sold.Data.Items.All(v => v.SoldToAgencyId == agency.TenantId && v.SoldAt != null), Is.True);

        var received = await manufacturerClient.GetAsync<PagedResult<BuyRequestDto>>("api/buy-requests");
        Assert.That(received.Data.Items.Single(r => r.Id == buy.Data.Id).Vehicles, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task Buy_request_with_insufficient_stock_is_rejected_without_selling_anything()
    {
        var manufacturer = await _platform.CreateManufacturerAsync();
        var agency = await _platform.RegisterAsync(AccountRole.Agency);
        var stock = await _platform.AddStockAsync(manufacturer, vehicleCount: 1);

        var buy = await _platform.Manufacturer(agency.Token).PostAsync<BuyRequestDto>("api/buy-requests", new { variantId = stock.VariantId, quantity = 5 });

        Assert.That(buy.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(buy.Message, Does.Contain("Insufficient stock").And.Contain("requested 5, available 1"));
        Assert.That(await _platform.GetAvailableCountAsync(manufacturer, stock.VariantId), Is.EqualTo(1));
    }

    [Test]
    public async Task Specific_vehicles_can_only_be_bought_once()
    {
        var manufacturer = await _platform.CreateManufacturerAsync();
        var agency = await _platform.RegisterAsync(AccountRole.Agency);
        var stock = await _platform.AddStockAsync(manufacturer, vehicleCount: 2);
        var client = _platform.Manufacturer(agency.Token);

        var first = await client.PostAsync<BuyRequestDto>("api/buy-requests", new { vehicleIds = new[] { stock.VehicleIds[0] } });
        var second = await client.PostAsync<BuyRequestDto>("api/buy-requests", new { vehicleIds = stock.VehicleIds });

        Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.OK), first.Message);
        Assert.That(first.Data.Vehicles.Single().VehicleId, Is.EqualTo(stock.VehicleIds[0]));
        Assert.That(second.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(second.Message, Is.EqualTo($"Vehicles not available: {stock.VehicleIds[0]}"));
        Assert.That(await _platform.GetAvailableCountAsync(manufacturer, stock.VariantId), Is.EqualTo(1));
    }

    [Test]
    public async Task Buy_request_body_must_choose_variant_and_quantity_or_vehicle_ids()
    {
        var agency = await _platform.RegisterAsync(AccountRole.Agency);

        var both = await _platform.Manufacturer(agency.Token).PostAsync<object>("api/buy-requests", new { variantId = 1, quantity = 1, vehicleIds = new[] { 1 } });
        var none = await _platform.Manufacturer(agency.Token).PostAsync<object>("api/buy-requests", new { });

        Assert.That(both.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(both.ErrorCode, Is.EqualTo(ErrorCodes.VALIDATION_FAILED));
        Assert.That(none.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Only_agencies_can_create_buy_requests()
    {
        var manufacturer = await _platform.CreateManufacturerAsync();
        var stock = await _platform.AddStockAsync(manufacturer, vehicleCount: 1);

        var buy = await _platform.Manufacturer(manufacturer.Token).PostAsync<object>("api/buy-requests", new { variantId = stock.VariantId, quantity = 1 });

        Assert.That(buy.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task Catalog_lists_only_variants_that_have_available_vehicles()
    {
        var manufacturer = await _platform.CreateManufacturerAsync();
        var agency = await _platform.RegisterAsync(AccountRole.Agency);
        var modelName = TestPlatform.UniqueName("Catalog");
        var inStock = await _platform.AddStockAsync(manufacturer, vehicleCount: 1, modelName: modelName);
        var outOfStock = await _platform.AddStockAsync(manufacturer, vehicleCount: 0, modelName: modelName + "-empty");
        var client = _platform.Manufacturer(agency.Token);

        var catalog = await client.GetAsync<PagedResult<CatalogItemDto>>($"api/catalog?searchText={modelName}");

        Assert.That(catalog.StatusCode, Is.EqualTo(HttpStatusCode.OK), catalog.Message);
        var entry = catalog.Data.Items.Single();
        Assert.That(entry.VariantId, Is.EqualTo(inStock.VariantId));
        Assert.That(entry.AvailableCount, Is.EqualTo(1));
        Assert.That(entry.ManufacturerId, Is.EqualTo(manufacturer.TenantId));
        Assert.That(catalog.Data.Items.Any(i => i.VariantId == outOfStock.VariantId), Is.False);

        await client.PostAsync<BuyRequestDto>("api/buy-requests", new { variantId = inStock.VariantId, quantity = 1 });

        var afterSale = await client.GetAsync<PagedResult<CatalogItemDto>>($"api/catalog?searchText={modelName}");
        Assert.That(afterSale.Data.Items, Is.Empty);
    }
}
