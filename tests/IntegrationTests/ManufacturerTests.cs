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

    // @BR-platform-ui-001 @BR-platform-ui-010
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

    // @BR-platform-ui-001
    [Test]
    public async Task A_model_can_be_renamed_and_retyped()
    {
        var manufacturer = await _platform.CreateManufacturerAsync();
        var stock = await _platform.AddStockAsync(manufacturer, vehicleCount: 0, modelName: "Vios");
        var client = _platform.Manufacturer(manufacturer.Token);

        var update = await client.PutAsync<object>($"api/models/{stock.ModelId}", new { name = "Vios 2027", type = VehicleType.Motorcycle });

        Assert.That(update.StatusCode, Is.EqualTo(HttpStatusCode.OK), update.Message);
        var model = await GetModelAsync(client, stock.ModelId);
        Assert.That(model.Name, Is.EqualTo("Vios 2027"));
        Assert.That(model.Type, Is.EqualTo(VehicleType.Motorcycle));
    }

    [Test]
    public async Task A_model_change_without_a_type_is_refused()
    {
        var manufacturer = await _platform.CreateManufacturerAsync();
        var stock = await _platform.AddStockAsync(manufacturer, vehicleCount: 0);
        var client = _platform.Manufacturer(manufacturer.Token);

        var update = await client.PutAsync<object>($"api/models/{stock.ModelId}", new { name = "No type" });

        Assert.That(update.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var models = await client.GetAsync<List<VehicleModelDto>>("api/models");
        Assert.That(models.Data.Single().Type, Is.EqualTo(VehicleType.Car));
    }

    // @BR-platform-ui-005
    [Test]
    public async Task A_model_name_is_unique_within_the_manufacturer_ignoring_case()
    {
        var manufacturer = await _platform.CreateManufacturerAsync();
        var atlas = await _platform.AddStockAsync(manufacturer, vehicleCount: 0, modelName: "atlas");
        var boreal = await _platform.AddStockAsync(manufacturer, vehicleCount: 0, modelName: "Boreal");
        var client = _platform.Manufacturer(manufacturer.Token);

        var sameModel = await client.PutAsync<object>($"api/models/{atlas.ModelId}", new { name = "Atlas", type = VehicleType.Car });
        var taken = await client.PutAsync<object>($"api/models/{boreal.ModelId}", new { name = "ATLAS", type = VehicleType.Car });

        Assert.That(sameModel.StatusCode, Is.EqualTo(HttpStatusCode.OK), sameModel.Message);
        Assert.That(taken.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(taken.Message, Does.Contain("already exists"));
        Assert.That((await GetModelAsync(client, atlas.ModelId)).Name, Is.EqualTo("Atlas"));
        Assert.That((await GetModelAsync(client, boreal.ModelId)).Name, Is.EqualTo("Boreal"));
    }

    // @BR-platform-ui-005
    [Test]
    public async Task The_name_of_a_deleted_model_can_be_used_again()
    {
        var manufacturer = await _platform.CreateManufacturerAsync();
        var client = _platform.Manufacturer(manufacturer.Token);
        var first = await client.PostAsync<int>("api/models", new { name = "Comet", type = VehicleType.Car });

        var delete = await client.DeleteAsync<object>($"api/models/{first.Data}");
        var again = await client.PostAsync<int>("api/models", new { name = "Comet", type = VehicleType.Car });

        Assert.That(delete.StatusCode, Is.EqualTo(HttpStatusCode.OK), delete.Message);
        Assert.That(again.StatusCode, Is.EqualTo(HttpStatusCode.OK), again.Message);
    }

    // @BR-platform-ui-003 @ADR-platform-ui-005
    [Test]
    public async Task A_model_with_variants_cannot_be_deleted()
    {
        var manufacturer = await _platform.CreateManufacturerAsync();
        var stock = await _platform.AddStockAsync(manufacturer, vehicleCount: 0);
        var client = _platform.Manufacturer(manufacturer.Token);
        var second = await client.PostAsync<int>($"api/models/{stock.ModelId}/variants", new { name = "Sport", price = 1_000 });

        var withTwo = await client.DeleteAsync<object>($"api/models/{stock.ModelId}");
        await client.DeleteAsync<object>($"api/models/{stock.ModelId}/variants/{second.Data}");
        var withOne = await client.DeleteAsync<object>($"api/models/{stock.ModelId}");
        await client.DeleteAsync<object>($"api/models/{stock.ModelId}/variants/{stock.VariantId}");
        var withNone = await client.DeleteAsync<object>($"api/models/{stock.ModelId}");

        Assert.That(withTwo.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(withTwo.Message, Is.EqualTo("Model has 2 variants and can't be deleted"));
        Assert.That(withOne.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(withOne.Message, Is.EqualTo("Model has 1 variant and can't be deleted"));
        Assert.That(withNone.StatusCode, Is.EqualTo(HttpStatusCode.OK), withNone.Message);
        var models = await client.GetAsync<List<VehicleModelDto>>("api/models");
        Assert.That(models.Data.Any(m => m.Id == stock.ModelId), Is.False);
    }

    // @BR-platform-ui-006
    [Test]
    public async Task A_new_variant_price_applies_only_to_later_purchases()
    {
        var manufacturer = await _platform.CreateManufacturerAsync();
        var agency = await _platform.RegisterAsync(AccountRole.Agency);
        var stock = await _platform.AddStockAsync(manufacturer, vehicleCount: 2, price: 25_000m);
        var client = _platform.Manufacturer(manufacturer.Token);
        var buyer = _platform.Manufacturer(agency.Token);
        var variantUrl = $"api/models/{stock.ModelId}/variants/{stock.VariantId}";

        var before = await buyer.PostAsync<BuyRequestDto>("api/buy-requests", new { variantId = stock.VariantId, quantity = 1 });
        var update = await client.PutAsync<object>(variantUrl, new { name = "Facelift", price = 27_000 });
        var after = await buyer.PostAsync<BuyRequestDto>("api/buy-requests", new { variantId = stock.VariantId, quantity = 1 });

        Assert.That(update.StatusCode, Is.EqualTo(HttpStatusCode.OK), update.Message);
        Assert.That(after.Data.TotalAmount, Is.EqualTo(27_000m));
        var received = await client.GetAsync<PagedResult<BuyRequestDto>>("api/buy-requests");
        var older = received.Data.Items.Single(r => r.Id == before.Data.Id);
        Assert.That(older.TotalAmount, Is.EqualTo(25_000m));
        Assert.That(older.Vehicles.Single().UnitPrice, Is.EqualTo(25_000m));
        Assert.That((await GetModelAsync(client, stock.ModelId)).Variants.Single().Name, Is.EqualTo("Facelift"));
    }

    [Test]
    public async Task A_variant_price_cannot_be_corrected_to_zero()
    {
        var manufacturer = await _platform.CreateManufacturerAsync();
        var stock = await _platform.AddStockAsync(manufacturer, vehicleCount: 0, price: 25_000m);
        var client = _platform.Manufacturer(manufacturer.Token);

        var update = await client.PutAsync<object>($"api/models/{stock.ModelId}/variants/{stock.VariantId}", new { name = "Free", price = 0 });

        Assert.That(update.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(update.ErrorCode, Is.EqualTo(ErrorCodes.VALIDATION_FAILED));
        Assert.That((await GetModelAsync(client, stock.ModelId)).Variants.Single().Price, Is.EqualTo(25_000m));
    }

    // @BR-platform-ui-004 @ADR-platform-ui-005
    [Test]
    public async Task A_variant_with_a_sold_vehicle_cannot_be_deleted()
    {
        var manufacturer = await _platform.CreateManufacturerAsync();
        var agency = await _platform.RegisterAsync(AccountRole.Agency);
        var stock = await _platform.AddStockAsync(manufacturer, vehicleCount: 1);
        await _platform.Manufacturer(agency.Token).PostAsync<BuyRequestDto>("api/buy-requests", new { variantId = stock.VariantId, quantity = 1 });
        var client = _platform.Manufacturer(manufacturer.Token);

        var delete = await client.DeleteAsync<object>($"api/models/{stock.ModelId}/variants/{stock.VariantId}");

        Assert.That(delete.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(delete.Message, Is.EqualTo("Variant has 1 vehicle and can't be deleted"));
        Assert.That((await GetModelAsync(client, stock.ModelId)).Variants.Single().Id, Is.EqualTo(stock.VariantId));
    }

    // @BR-platform-ui-004
    [Test]
    public async Task A_variant_whose_only_vehicle_was_deleted_can_be_deleted()
    {
        var manufacturer = await _platform.CreateManufacturerAsync();
        var stock = await _platform.AddStockAsync(manufacturer, vehicleCount: 1);
        var client = _platform.Manufacturer(manufacturer.Token);
        await client.DeleteAsync<object>($"api/vehicles/{stock.VehicleIds[0]}");

        var delete = await client.DeleteAsync<object>($"api/models/{stock.ModelId}/variants/{stock.VariantId}");

        Assert.That(delete.StatusCode, Is.EqualTo(HttpStatusCode.OK), delete.Message);
        Assert.That((await GetModelAsync(client, stock.ModelId)).Variants, Is.Empty);
    }

    [Test]
    public async Task A_variant_is_only_found_under_its_own_model()
    {
        var manufacturer = await _platform.CreateManufacturerAsync();
        var stock = await _platform.AddStockAsync(manufacturer, vehicleCount: 0);
        var otherModel = await _platform.AddStockAsync(manufacturer, vehicleCount: 0);
        var client = _platform.Manufacturer(manufacturer.Token);
        var wrongUrl = $"api/models/{otherModel.ModelId}/variants/{stock.VariantId}";

        var update = await client.PutAsync<object>(wrongUrl, new { name = "Moved", price = 1 });
        var delete = await client.DeleteAsync<object>(wrongUrl);

        Assert.That(update.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(update.Message, Is.EqualTo("Variant not found"));
        Assert.That(delete.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(delete.Message, Is.EqualTo("Variant not found"));
        Assert.That((await GetModelAsync(client, stock.ModelId)).Variants.Single().Price, Is.EqualTo(stock.Price));
    }

    // @BR-platform-ui-001
    [Test]
    public async Task Manufacturers_cannot_change_each_others_models_and_variants()
    {
        var owner = await _platform.CreateManufacturerAsync();
        var other = await _platform.CreateManufacturerAsync();
        var stock = await _platform.AddStockAsync(owner, vehicleCount: 0, modelName: "Delta");
        var otherClient = _platform.Manufacturer(other.Token);
        var modelUrl = $"api/models/{stock.ModelId}";
        var variantUrl = $"{modelUrl}/variants/{stock.VariantId}";

        var results = new[]
        {
            await otherClient.PutAsync<object>(modelUrl, new { name = "Hacked", type = VehicleType.Motorcycle }),
            await otherClient.DeleteAsync<object>(modelUrl),
            await otherClient.PutAsync<object>(variantUrl, new { name = "Hacked", price = 1 }),
            await otherClient.DeleteAsync<object>(variantUrl)
        };

        Assert.That(results.Select(r => r.StatusCode), Is.All.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(results.Select(r => r.Message), Is.All.EqualTo("Unauthorized to change this model"));
        var model = await GetModelAsync(_platform.Manufacturer(owner.Token), stock.ModelId);
        Assert.That(model.Name, Is.EqualTo("Delta"));
        Assert.That(model.Type, Is.EqualTo(VehicleType.Car));
        Assert.That(model.Variants.Single().Price, Is.EqualTo(stock.Price));
        Assert.That(model.Variants.Single().Name, Does.Not.Contain("Hacked"));
    }

    [Test]
    public async Task A_manufacturer_can_correct_its_profile()
    {
        var manufacturer = await _platform.CreateManufacturerAsync("Old Name");
        var client = _platform.Manufacturer(manufacturer.Token);

        var update = await client.PutAsync<object>("api/manufacturers/me", new { name = "New Name", country = "VN" });
        var tooShort = await client.PutAsync<object>("api/manufacturers/me", new { name = "N", country = "US" });

        Assert.That(update.StatusCode, Is.EqualTo(HttpStatusCode.OK), update.Message);
        Assert.That(tooShort.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var me = await client.GetAsync<ManufacturerDto>("api/manufacturers/me");
        Assert.That(me.Data.Name, Is.EqualTo("New Name"));
        Assert.That(me.Data.Country, Is.EqualTo("VN"));
    }

    [Test]
    public async Task A_profile_cannot_be_corrected_before_it_exists()
    {
        var account = await _platform.RegisterAsync(AccountRole.Manufacturer);

        var update = await _platform.Manufacturer(account.Token).PutAsync<object>("api/manufacturers/me", new { name = "Early" });

        Assert.That(update.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(update.Message, Is.EqualTo("Manufacturer profile not found. Create it first"));
    }

    // @BR-platform-ui-010
    [Test]
    public async Task A_vehicle_bought_by_an_agency_cannot_be_changed_or_deleted()
    {
        var manufacturer = await _platform.CreateManufacturerAsync();
        var agency = await _platform.RegisterAsync(AccountRole.Agency);
        var stock = await _platform.AddStockAsync(manufacturer, vehicleCount: 1);
        await _platform.Manufacturer(agency.Token).PostAsync<BuyRequestDto>("api/buy-requests", new { variantId = stock.VariantId, quantity = 1 });
        var client = _platform.Manufacturer(manufacturer.Token);
        var url = $"api/vehicles/{stock.VehicleIds[0]}";

        var update = await client.PutAsync<object>(url, new { vin = TestPlatform.UniqueVin(), color = "Blue" });
        var delete = await client.DeleteAsync<object>(url);

        Assert.That(update.Message, Is.EqualTo("Sold vehicles cannot be changed"));
        Assert.That(delete.Message, Is.EqualTo("Sold vehicles cannot be deleted"));
    }

    // @BR-platform-ui-001
    [Test]
    public async Task The_newest_vehicle_is_first_in_the_list()
    {
        var manufacturer = await _platform.CreateManufacturerAsync();
        var stock = await _platform.AddStockAsync(manufacturer, vehicleCount: 3);

        var firstPage = await _platform.Manufacturer(manufacturer.Token).GetAsync<PagedResult<VehicleDto>>("api/vehicles?pageSize=2");

        Assert.That(firstPage.Data.Items.Select(v => v.Id), Is.EqualTo(new[] { stock.VehicleIds[2], stock.VehicleIds[1] }));
    }

    private static async Task<VehicleModelDto> GetModelAsync(ApiClient client, int modelId)
    {
        var models = await client.GetAsync<List<VehicleModelDto>>("api/models");
        return models.Data.Single(m => m.Id == modelId);
    }
}
