using System.Net;
using Agency.Application.Dtos;
using Agency.Domain.Enums;
using Agency.Infrastructure.Data;
using Identity.Domain.Enums;
using IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shared.Application.Constants;
using Shared.Application.Models;
using Shared.Application.Security;
using Shared.Infrastructure.Sharding;

namespace IntegrationTests;

[TestFixture]
public class AgencyTests
{
    private TestPlatform _platform;

    [OneTimeSetUp]
    public void OneTimeSetUp() => _platform = new TestPlatform();

    [OneTimeTearDown]
    public async Task OneTimeTearDown() => await _platform.DisposeAsync();

    [TearDown]
    public void TearDown() => _platform.ManufacturerOutage.IsDown = false;

    [Test]
    public async Task Import_by_quantity_copies_the_vehicles_and_records_import_transactions()
    {
        var manufacturer = await _platform.CreateManufacturerAsync("Import Motors");
        var agency = await _platform.CreateAgencyAsync();
        var stock = await _platform.AddStockAsync(manufacturer, vehicleCount: 3, price: 12_500m);
        var client = _platform.Agency(agency.Token);

        var import = await client.PostAsync<ImportResultDto>("api/imports", new { variantId = stock.VariantId, quantity = 2 });

        Assert.That(import.StatusCode, Is.EqualTo(HttpStatusCode.OK), import.Message);
        Assert.That(import.Data.ManufacturerId, Is.EqualTo(manufacturer.TenantId));
        Assert.That(import.Data.ManufacturerName, Is.EqualTo("Import Motors"));
        Assert.That(import.Data.TotalAmount, Is.EqualTo(25_000m));
        Assert.That(import.Data.Vehicles, Has.Count.EqualTo(2));
        Assert.That(import.Data.Vehicles.All(v =>
            v.Status == ImportedVehicleStatus.InStock &&
            v.PurchasePrice == 12_500m &&
            v.ModelId == stock.ModelId &&
            v.VariantId == stock.VariantId &&
            v.ManufacturerName == "Import Motors" &&
            v.ModelName.Length > 0 &&
            v.Vin.Length == 17 &&
            v.BuyRequestId == import.Data.BuyRequestId), Is.True);

        var inventory = await client.GetAsync<PagedResult<InventoryItemDto>>("api/inventory");
        Assert.That(inventory.Data.TotalCount, Is.EqualTo(2));

        var transactions = await client.GetAsync<PagedResult<TransactionDto>>("api/transactions?type=Import");
        Assert.That(transactions.Data.Items, Has.Count.EqualTo(2));
        Assert.That(transactions.Data.Items.All(t => t.Amount == 12_500m && t.BuyRequestId == import.Data.BuyRequestId), Is.True);

        // The manufacturer's stock went down by the imported quantity.
        Assert.That(await _platform.GetAvailableCountAsync(manufacturer, stock.VariantId), Is.EqualTo(1));
    }

    [Test]
    public async Task Import_of_specific_vehicles()
    {
        var manufacturer = await _platform.CreateManufacturerAsync();
        var agency = await _platform.CreateAgencyAsync();
        var stock = await _platform.AddStockAsync(manufacturer, vehicleCount: 3);
        var wanted = new[] { stock.VehicleIds[0], stock.VehicleIds[2] };

        var import = await _platform.Agency(agency.Token).PostAsync<ImportResultDto>("api/imports", new { vehicleIds = wanted });

        Assert.That(import.StatusCode, Is.EqualTo(HttpStatusCode.OK), import.Message);
        Assert.That(import.Data.Vehicles.Select(v => v.VehicleId), Is.EquivalentTo(wanted));
        Assert.That(await _platform.GetAvailableCountAsync(manufacturer, stock.VariantId), Is.EqualTo(1));
    }

    [Test]
    public async Task Import_with_insufficient_stock_returns_the_manufacturer_error_and_imports_nothing()
    {
        var manufacturer = await _platform.CreateManufacturerAsync();
        var agency = await _platform.CreateAgencyAsync();
        var stock = await _platform.AddStockAsync(manufacturer, vehicleCount: 1);
        var client = _platform.Agency(agency.Token);

        var import = await client.PostAsync<ImportResultDto>("api/imports", new { variantId = stock.VariantId, quantity = 2 });

        Assert.That(import.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(import.Message, Does.Contain("Insufficient stock"));

        var inventory = await client.GetAsync<PagedResult<InventoryItemDto>>("api/inventory");
        Assert.That(inventory.Data.TotalCount, Is.EqualTo(0));
        Assert.That(await _platform.GetAvailableCountAsync(manufacturer, stock.VariantId), Is.EqualTo(1));
    }

    [Test]
    public async Task Import_requires_an_agency_profile()
    {
        var account = await _platform.RegisterAsync(AccountRole.Agency);

        var import = await _platform.Agency(account.Token).PostAsync<ImportResultDto>("api/imports", new { variantId = 1, quantity = 1 });

        Assert.That(import.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(import.Message, Is.EqualTo("Agency profile not found. Create it first"));
    }

    [Test]
    public async Task Agency_endpoints_require_the_agency_role()
    {
        var manufacturer = await _platform.CreateManufacturerAsync();

        var result = await _platform.Agency(manufacturer.Token).GetAsync<object>("api/inventory");

        Assert.That(result.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task Selling_a_vehicle_records_the_sale_and_it_cannot_be_sold_twice()
    {
        var manufacturer = await _platform.CreateManufacturerAsync();
        var agency = await _platform.CreateAgencyAsync();
        var stock = await _platform.AddStockAsync(manufacturer, vehicleCount: 1, price: 10_000m);
        var client = _platform.Agency(agency.Token);

        var import = await client.PostAsync<ImportResultDto>("api/imports", new { variantId = stock.VariantId, quantity = 1 });
        var importedVehicleId = import.Data.Vehicles.Single().Id;

        var customer = await client.PostAsync<int>("api/customers", new { fullName = "Jane Doe", email = "jane@example.com", phoneNumber = "+1 555 0100" });
        Assert.That(customer.StatusCode, Is.EqualTo(HttpStatusCode.OK), customer.Message);

        var sale = await client.PostAsync<object>($"api/inventory/{importedVehicleId}/sell", new { customerId = customer.Data, salePrice = 13_000m });
        Assert.That(sale.StatusCode, Is.EqualTo(HttpStatusCode.OK), sale.Message);

        var soldItem = (await client.GetAsync<PagedResult<InventoryItemDto>>("api/inventory?status=Sold")).Data.Items.Single();
        Assert.That(soldItem.Id, Is.EqualTo(importedVehicleId));
        Assert.That(soldItem.SalePrice, Is.EqualTo(13_000m));
        Assert.That(soldItem.CustomerId, Is.EqualTo(customer.Data));
        Assert.That(soldItem.SoldAt, Is.Not.Null);

        var sales = await client.GetAsync<PagedResult<TransactionDto>>("api/transactions?type=Sale");
        var saleTransaction = sales.Data.Items.Single();
        Assert.That(saleTransaction.Amount, Is.EqualTo(13_000m));
        Assert.That(saleTransaction.CustomerName, Is.EqualTo("Jane Doe"));
        Assert.That(saleTransaction.ImportedVehicleId, Is.EqualTo(importedVehicleId));

        var all = await client.GetAsync<PagedResult<TransactionDto>>("api/transactions");
        Assert.That(all.Data.Items.Select(t => t.Type), Is.EquivalentTo(new[] { TransactionType.Import, TransactionType.Sale }));

        var again = await client.PostAsync<object>($"api/inventory/{importedVehicleId}/sell", new { customerId = customer.Data, salePrice = 13_000m });
        Assert.That(again.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(again.Message, Is.EqualTo("Vehicle is already sold"));
    }

    [Test]
    public async Task Agency_keeps_working_while_the_manufacturer_service_is_down()
    {
        var manufacturer = await _platform.CreateManufacturerAsync();
        var agency = await _platform.CreateAgencyAsync();
        var stock = await _platform.AddStockAsync(manufacturer, vehicleCount: 2);
        var client = _platform.Agency(agency.Token);

        var import = await client.PostAsync<ImportResultDto>("api/imports", new { variantId = stock.VariantId, quantity = 1 });
        Assert.That(import.StatusCode, Is.EqualTo(HttpStatusCode.OK), import.Message);

        _platform.ManufacturerOutage.IsDown = true;

        // Importing needs the Manufacturer service...
        var importWhileDown = await client.PostAsync<ImportResultDto>("api/imports", new { variantId = stock.VariantId, quantity = 1 });
        Assert.That(importWhileDown.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
        Assert.That(importWhileDown.ErrorCode, Is.EqualTo(ErrorCodes.SERVICE_UNAVAILABLE));

        // ...but everything else runs on the agency's own copies.
        var inventory = await client.GetAsync<PagedResult<InventoryItemDto>>("api/inventory");
        Assert.That(inventory.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var item = inventory.Data.Items.Single();
        Assert.That(item.ModelId, Is.EqualTo(stock.ModelId));
        Assert.That(item.VariantId, Is.EqualTo(stock.VariantId));

        var customer = await client.PostAsync<int>("api/customers", new { fullName = "Offline Buyer" });
        Assert.That(customer.StatusCode, Is.EqualTo(HttpStatusCode.OK), customer.Message);

        var sale = await client.PostAsync<object>($"api/inventory/{item.Id}/sell", new { customerId = customer.Data, salePrice = 30_000m });
        Assert.That(sale.StatusCode, Is.EqualTo(HttpStatusCode.OK), sale.Message);

        var transactions = await client.GetAsync<PagedResult<TransactionDto>>("api/transactions");
        Assert.That(transactions.Data.TotalCount, Is.EqualTo(2));

        _platform.ManufacturerOutage.IsDown = false;

        var importAfterRecovery = await client.PostAsync<ImportResultDto>("api/imports", new { variantId = stock.VariantId, quantity = 1 });
        Assert.That(importAfterRecovery.StatusCode, Is.EqualTo(HttpStatusCode.OK), importAfterRecovery.Message);
    }

    [Test]
    public async Task Agencies_are_placed_on_shards_by_the_hash_ring_and_only_see_their_own_data()
    {
        var resolver = _platform.AgencyApi.Services.GetRequiredService<IShardResolver>();

        // Create agencies until both shards are used and one shard holds at least two agencies.
        var agencies = new List<TestAccount>();
        while (agencies.Count < 40)
        {
            agencies.Add(await _platform.CreateAgencyAsync());
            var perShard = agencies.GroupBy(a => resolver.Resolve(a.TenantId).Name).ToList();
            if (perShard.Count == TestPlatform.AgencyShardNames.Length && perShard.Any(g => g.Count() >= 2))
            {
                break;
            }
        }

        var shardOfAgency = agencies.ToDictionary(a => a.TenantId, a => resolver.Resolve(a.TenantId).Name);
        Assert.That(shardOfAgency.Values.Distinct().Count(), Is.EqualTo(2), "Agencies should be spread over both shards");

        // Every agency row is stored in exactly the shard the ring picks for it.
        var factory = _platform.AgencyApi.Services.GetRequiredService<AgencyDbContextFactory>();
        foreach (var shard in resolver.AllShards)
        {
            await using var context = factory.Create(shard, AnonymousCurrentUser.Instance);
            var stored = await context.Agencies.IgnoreQueryFilters().Select(a => a.Id).ToListAsync();

            var expected = shardOfAgency.Where(kv => kv.Value == shard.Name).Select(kv => kv.Key);
            var unexpected = shardOfAgency.Where(kv => kv.Value != shard.Name).Select(kv => kv.Key);

            Assert.That(stored, Is.SupersetOf(expected));
            Assert.That(stored.Intersect(unexpected), Is.Empty);
        }

        // Two agencies sharing a shard still only see their own customers.
        var neighbours = agencies.GroupBy(a => shardOfAgency[a.TenantId]).First(g => g.Count() >= 2).Take(2).ToList();
        var marker = TestPlatform.UniqueName("Customer");

        foreach (var agency in neighbours)
        {
            var created = await _platform.Agency(agency.Token).PostAsync<int>("api/customers", new { fullName = $"{marker} of {agency.TenantId:N}" });
            Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.OK), created.Message);
        }

        foreach (var agency in neighbours)
        {
            var customers = await _platform.Agency(agency.Token).GetAsync<PagedResult<CustomerDto>>($"api/customers?searchText={marker}");
            Assert.That(customers.Data.Items.Single().FullName, Does.EndWith(agency.TenantId.ToString("N")));
        }
    }

    [Test]
    public async Task Agencies_cannot_sell_vehicles_of_another_agency()
    {
        var manufacturer = await _platform.CreateManufacturerAsync();
        var owner = await _platform.CreateAgencyAsync();
        var other = await _platform.CreateAgencyAsync();
        var stock = await _platform.AddStockAsync(manufacturer, vehicleCount: 1);

        var import = await _platform.Agency(owner.Token).PostAsync<ImportResultDto>("api/imports", new { variantId = stock.VariantId, quantity = 1 });
        var otherCustomer = await _platform.Agency(other.Token).PostAsync<int>("api/customers", new { fullName = "Someone Else" });

        var sale = await _platform.Agency(other.Token).PostAsync<object>(
            $"api/inventory/{import.Data.Vehicles.Single().Id}/sell",
            new { customerId = otherCustomer.Data, salePrice = 1_000m });

        Assert.That(sale.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(sale.Message, Is.EqualTo("Vehicle not found in inventory"));
    }

    [Test]
    public async Task Reserved_vehicle_can_only_be_sold_for_the_order_that_reserved_it()
    {
        var manufacturer = await _platform.CreateManufacturerAsync();
        var stock = await _platform.AddStockAsync(manufacturer, vehicleCount: 1);
        var agency = await _platform.CreateAgencyAsync();
        var client = _platform.Agency(agency.Token);
        var import = await client.PostAsync<ImportResultDto>("api/imports", new { variantId = stock.VariantId, quantity = 1 });
        var id = import.Data.Vehicles.Single().Id;
        var customerId = (await client.PostAsync<int>("api/customers", new { fullName = "Jane Doe" })).Data;

        var reserve = await client.PostAsync<object>($"api/inventory/{id}/reserve", new { orderId = 7 });
        Assert.That(reserve.StatusCode, Is.EqualTo(HttpStatusCode.OK), reserve.Message);

        var secondReserve = await client.PostAsync<object>($"api/inventory/{id}/reserve", new { orderId = 8 });
        Assert.That(secondReserve.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var directSale = await client.PostAsync<object>($"api/inventory/{id}/sell", new { customerId, salePrice = 100m });
        Assert.That(directSale.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        var sale = await client.PostAsync<object>($"api/inventory/{id}/sell", new { customerId, salePrice = 100m, orderId = 7 });
        Assert.That(sale.StatusCode, Is.EqualTo(HttpStatusCode.OK), sale.Message);
    }
}
