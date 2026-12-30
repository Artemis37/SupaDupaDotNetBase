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

    // @ADR-platform-ui-006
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

    // @BR-platform-ui-002
    [Test]
    public async Task Customer_can_be_corrected_and_saved_unchanged()
    {
        var agency = _platform.Agency((await _platform.CreateAgencyAsync()).Token);
        var id = await CreateCustomerAsync(agency);
        var corrected = new { fullName = "Jane Roe", email = "roe@example.com", phoneNumber = "+1 555 0199" };

        var update = await agency.PutAsync<object>($"api/customers/{id}", corrected);
        Assert.That(update.StatusCode, Is.EqualTo(HttpStatusCode.OK), update.Message);

        var customer = (await GetCustomersAsync(agency)).Single();
        Assert.That(
            (customer.Id, customer.FullName, customer.Email, customer.PhoneNumber),
            Is.EqualTo((id, "Jane Roe", "roe@example.com", "+1 555 0199")));

        // @BR-platform-ui-007
        var unchanged = await agency.PutAsync<object>($"api/customers/{id}", corrected);
        Assert.That(unchanged.StatusCode, Is.EqualTo(HttpStatusCode.OK), unchanged.Message);
    }

    // @BR-platform-ui-007
    [TestCase("", "jane@example.com", "+1 555 0100")]
    [TestCase("Jane Doe", "not-an-email", "+1 555 0100")]
    [TestCase("Jane Doe", "jane@example.com", "not a phone")]
    public async Task Customer_correction_must_meet_the_requirements_of_a_new_customer(string fullName, string email, string phoneNumber)
    {
        var agency = _platform.Agency((await _platform.CreateAgencyAsync()).Token);
        var id = await CreateCustomerAsync(agency);

        var update = await agency.PutAsync<object>($"api/customers/{id}", new { fullName, email, phoneNumber });

        Assert.That(update.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), update.Message);
        Assert.That((await GetCustomersAsync(agency)).Single().FullName, Is.EqualTo("Jane Doe"));
    }

    // @BR-platform-ui-002
    [Test]
    public async Task Agency_cannot_change_or_delete_a_customer_of_another_agency()
    {
        var owner = await _platform.CreateAgencyAsync();
        var ownerClient = _platform.Agency(owner.Token);
        var id = await CreateCustomerAsync(ownerClient);

        // One other agency in the owner's shard (only the agency filter separates them) and one in the other shard.
        var others = new[] { await CreateAgencyOnShardAsync(owner, sameShard: true), await CreateAgencyOnShardAsync(owner, sameShard: false) };

        foreach (var other in others)
        {
            var client = _platform.Agency(other.Token);

            var update = await client.PutAsync<object>($"api/customers/{id}", new { fullName = "Taken Over" });
            Assert.That(update.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(update.Message, Is.EqualTo("Customer not found"));

            var delete = await client.DeleteAsync<object>($"api/customers/{id}");
            Assert.That(delete.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(delete.Message, Is.EqualTo("Customer not found"));
        }

        Assert.That((await GetCustomersAsync(ownerClient)).Single().FullName, Is.EqualTo("Jane Doe"));
    }

    // @BR-platform-ui-002
    // @BR-platform-ui-011
    [Test]
    public async Task Customer_without_purchases_can_be_deleted()
    {
        var agency = _platform.Agency((await _platform.CreateAgencyAsync()).Token);
        var id = await CreateCustomerAsync(agency);

        var delete = await agency.DeleteAsync<object>($"api/customers/{id}");

        Assert.That(delete.StatusCode, Is.EqualTo(HttpStatusCode.OK), delete.Message);
        Assert.That(await GetCustomersAsync(agency), Is.Empty);
    }

    // @BR-platform-ui-011
    [Test]
    public async Task Customer_who_bought_a_vehicle_cannot_be_deleted()
    {
        var manufacturer = await _platform.CreateManufacturerAsync();
        var stock = await _platform.AddStockAsync(manufacturer, vehicleCount: 1);
        var agency = _platform.Agency((await _platform.CreateAgencyAsync()).Token);
        var import = await agency.PostAsync<ImportResultDto>("api/imports", new { variantId = stock.VariantId, quantity = 1 });
        var id = await CreateCustomerAsync(agency);
        var sale = await agency.PostAsync<object>(
            $"api/inventory/{import.Data.Vehicles.Single().Id}/sell", new { customerId = id, salePrice = 1_000m });
        Assert.That(sale.StatusCode, Is.EqualTo(HttpStatusCode.OK), sale.Message);

        var delete = await agency.DeleteAsync<object>($"api/customers/{id}");

        Assert.That(delete.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(delete.Message, Is.EqualTo("Customer has purchases and can't be deleted"));
        Assert.That((await GetCustomersAsync(agency)).Single().Id, Is.EqualTo(id));
    }

    // @BR-platform-ui-008
    [Test]
    public async Task Agency_can_correct_its_profile()
    {
        var agency = _platform.Agency((await _platform.CreateAgencyAsync()).Token);

        var update = await agency.PutAsync<object>("api/agencies/me", new { name = "Hanoi Cars", address = "2 New Street" });
        Assert.That(update.StatusCode, Is.EqualTo(HttpStatusCode.OK), update.Message);

        var profile = (await agency.GetAsync<AgencyDto>("api/agencies/me")).Data;
        Assert.That((profile.Name, profile.Address), Is.EqualTo(("Hanoi Cars", "2 New Street")));

        // @BR-platform-ui-007
        var invalid = await agency.PutAsync<object>("api/agencies/me", new { name = "" });
        Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    // @BR-platform-ui-008
    [Test]
    public async Task Agency_profile_cannot_be_corrected_before_it_exists()
    {
        var account = await _platform.RegisterAsync(AccountRole.Agency);

        var update = await _platform.Agency(account.Token).PutAsync<object>("api/agencies/me", new { name = "Hanoi Cars" });

        Assert.That(update.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(update.Message, Is.EqualTo("Agency profile not found. Create it first"));
    }

    [Test]
    public async Task Customers_and_inventory_can_be_looked_up_by_ids()
    {
        var manufacturer = await _platform.CreateManufacturerAsync();
        var stock = await _platform.AddStockAsync(manufacturer, vehicleCount: 4);
        var owner = await _platform.CreateAgencyAsync();
        var client = _platform.Agency(owner.Token);
        var other = _platform.Agency((await CreateAgencyOnShardAsync(owner, sameShard: true)).Token);

        var customers = new[] { await CreateCustomerAsync(client), await CreateCustomerAsync(client), await CreateCustomerAsync(client) };
        var foreignCustomer = await CreateCustomerAsync(other);
        var vehicles = (await client.PostAsync<ImportResultDto>("api/imports", new { variantId = stock.VariantId, quantity = 3 }))
            .Data.Vehicles.Select(v => v.Id).ToList();
        var foreignVehicle = (await other.PostAsync<ImportResultDto>("api/imports", new { variantId = stock.VariantId, quantity = 1 }))
            .Data.Vehicles.Single().Id;

        var foundCustomers = await client.GetAsync<PagedResult<CustomerDto>>(
            $"api/customers?ids={customers[0]}&ids={customers[2]}&ids={foreignCustomer}");
        Assert.That(foundCustomers.Data.Items.Select(c => c.Id), Is.EquivalentTo(new[] { customers[0], customers[2] }));
        Assert.That(foundCustomers.Data.TotalCount, Is.EqualTo(2));

        var foundVehicles = await client.GetAsync<PagedResult<InventoryItemDto>>(
            $"api/inventory?ids={vehicles[0]}&ids={vehicles[2]}&ids={foreignVehicle}");
        Assert.That(foundVehicles.Data.Items.Select(v => v.Id), Is.EquivalentTo(new[] { vehicles[0], vehicles[2] }));
        Assert.That(foundVehicles.Data.TotalCount, Is.EqualTo(2));
    }

    [TestCase("api/customers")]
    [TestCase("api/inventory")]
    public async Task Lookup_takes_at_most_100_ids(string url)
    {
        var agency = _platform.Agency((await _platform.CreateAgencyAsync()).Token);
        string Query(int count) => url + "?" + string.Join("&", Enumerable.Range(1, count).Select(id => $"ids={id}"));

        var atLimit = await agency.GetAsync<object>(Query(100));
        var overLimit = await agency.GetAsync<object>(Query(101));

        Assert.That(atLimit.StatusCode, Is.EqualTo(HttpStatusCode.OK), atLimit.Message);
        Assert.That(overLimit.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    private static async Task<int> CreateCustomerAsync(ApiClient agency)
    {
        var created = await agency.PostAsync<int>(
            "api/customers", new { fullName = "Jane Doe", email = "jane@example.com", phoneNumber = "+1 555 0100" });
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.OK), created.Message);

        return created.Data;
    }

    private static async Task<List<CustomerDto>> GetCustomersAsync(ApiClient agency) =>
        (await agency.GetAsync<PagedResult<CustomerDto>>("api/customers")).Data.Items;

    private async Task<TestAccount> CreateAgencyOnShardAsync(TestAccount neighbour, bool sameShard)
    {
        var resolver = _platform.AgencyApi.Services.GetRequiredService<IShardResolver>();
        var shard = resolver.Resolve(neighbour.TenantId).Name;

        for (var attempt = 0; attempt < 40; attempt++)
        {
            var agency = await _platform.CreateAgencyAsync();
            if ((resolver.Resolve(agency.TenantId).Name == shard) == sameShard)
            {
                return agency;
            }
        }

        throw new AssertionException("No agency landed on the wanted shard");
    }
}
