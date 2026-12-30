using System.Net;
using System.Text.Json;
using Agency.Application.Dtos;
using Agency.Infrastructure.Data;
using Identity.Domain.Enums;
using IntegrationTests.Infrastructure;
using Manufacturer.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Payment.Api.Services;
using Sales.Api.Data;
using Shared.Application.Market;
using Shared.Application.Security;
using Shared.Infrastructure.Sharding;

namespace IntegrationTests;

/// <summary>The figures of the dashboard, which are about all companies. Every test starts without any company.</summary>
[TestFixture]
public class MarketTests
{
    private TestPlatform _platform;

    [SetUp]
    public void SetUp() => _platform = new TestPlatform();

    [TearDown]
    public async Task TearDown() => await _platform.DisposeAsync();

    // ---------- Manufacturers ----------

    // @BR-dashboard-004 @BR-dashboard-005 @ADR-dashboard-005
    [Test]
    public async Task Manufacturers_are_ranked_by_the_vehicles_agencies_bought_at_the_price_of_that_moment()
    {
        var small = await _platform.CreateManufacturerAsync("Small");
        var large = await _platform.CreateManufacturerAsync("Large");
        await _platform.CreateManufacturerAsync("Sold nothing");
        var smallStock = await _platform.AddStockAsync(small, vehicleCount: 1, price: 90_000m);
        var largeStock = await _platform.AddStockAsync(large, vehicleCount: 5, price: 25_000m);
        var agency = await _platform.CreateAgencyAsync();
        await ImportAsync(agency, smallStock, 1);
        await ImportAsync(agency, largeStock, 3);
        var newPrice = await _platform.Manufacturer(large.Token).PutAsync<object>(
            $"api/models/{largeStock.ModelId}/variants/{largeStock.VariantId}", new { name = "New price", price = 40_000m });
        Assert.That(newPrice.StatusCode, Is.EqualTo(HttpStatusCode.OK), newPrice.Message);

        var figures = await SalesAsync(_platform.Manufacturer(agency.Token));

        Assert.That(figures.Top, Is.EqualTo(new[] { new CompanySales("Large", 3, 75_000m), new CompanySales("Small", 1, 90_000m) }));
        Assert.That((figures.VehiclesSold, figures.SalesValue), Is.EqualTo((4, 165_000m)));
    }

    // @BR-dashboard-010
    [Test]
    public async Task Only_vehicles_a_manufacturer_can_still_sell_are_its_stock()
    {
        var manufacturer = await _platform.CreateManufacturerAsync("Acme");
        var soldOut = await _platform.CreateManufacturerAsync("Sold out");
        var stock = await _platform.AddStockAsync(manufacturer, vehicleCount: 4);
        var agency = await _platform.CreateAgencyAsync();
        await ImportAsync(agency, stock, 1);
        await ImportAsync(agency, await _platform.AddStockAsync(soldOut, vehicleCount: 1), 1);
        var deleted = await _platform.Manufacturer(manufacturer.Token).DeleteAsync<object>($"api/vehicles/{stock.VehicleIds[3]}");
        Assert.That(deleted.StatusCode, Is.EqualTo(HttpStatusCode.OK), deleted.Message);

        var top = await StockAsync(_platform.Manufacturer(agency.Token));

        Assert.That(top, Is.EqualTo(new[] { new CompanyStock("Acme", 2) }));
    }

    // @BR-dashboard-006 @BR-dashboard-007
    [Test]
    public async Task Manufacturer_sales_belong_to_the_month_in_which_the_agency_bought()
    {
        var manufacturer = await _platform.CreateManufacturerAsync("Acme");
        var agency = await _platform.CreateAgencyAsync();
        await ImportAsync(agency, await _platform.AddStockAsync(manufacturer, vehicleCount: 1), 1);
        using (var scope = _platform.ManufacturerApi.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ManufacturerDbContext>();
            await db.BuyRequests.ExecuteUpdateAsync(r => r.SetProperty(x => x.DecidedAt, new DateTime(2025, 11, 30, 23, 59, 59)));
        }

        await AssertOnlySoldInNovember2025Async(_platform.Manufacturer(agency.Token));
    }

    // ---------- Agencies ----------

    // @BR-dashboard-003 @BR-dashboard-005 @ADR-dashboard-002
    [Test]
    public async Task Agencies_on_all_shards_are_in_one_ranking_and_one_total()
    {
        var (first, second) = await CreateAgenciesOnBothShardsAsync();
        var stock = await _platform.AddStockAsync(await _platform.CreateManufacturerAsync(), vehicleCount: 6);
        await SellAsync(first, await ImportAsync(first, stock, 3), salePrice: 30_000m);
        await SellAsync(second, await ImportAsync(second, stock, 2), salePrice: 60_000m);
        await ImportAsync(first, stock, 1);

        var figures = await SalesAsync(_platform.Agency(second.Token));

        Assert.That(figures.Top, Is.EqualTo(new[] { new CompanySales("First", 3, 90_000m), new CompanySales("Second", 2, 120_000m) }));
        Assert.That((figures.VehiclesSold, figures.SalesValue), Is.EqualTo((5, 210_000m)));
        Assert.That(await StockAsync(_platform.Agency(second.Token)), Is.EqualTo(new[] { new CompanyStock("First", 1) }));
    }

    // @BR-dashboard-003 @BR-dashboard-010
    [Test]
    public async Task A_failed_order_is_not_a_sale_and_its_reserved_vehicle_is_not_stock()
    {
        var agency = await _platform.CreateAgencyAsync("City Cars");
        var stock = await _platform.AddStockAsync(await _platform.CreateManufacturerAsync(), vehicleCount: 2);
        var vehicles = await ImportAsync(agency, stock, 2);
        var customerId = await AddCustomerAsync(agency);
        _platform.PaymentApi.Services.GetRequiredService<PaymentBehavior>().Mode = PaymentMode.Decline;

        var order = await _platform.Sales(agency.Token).PostAsync<Order>("api/orders",
            new { importedVehicleId = vehicles[0], customerId, amount = 30_000m });

        Assert.That(order.Data.Status, Is.EqualTo(OrderStatus.Failed));
        Assert.That((await SalesAsync(_platform.Agency(agency.Token))).VehiclesSold, Is.Zero);
        Assert.That(await StockAsync(_platform.Agency(agency.Token)), Is.EqualTo(new[] { new CompanyStock("City Cars", 1) }));
    }

    // @BR-dashboard-006 @BR-dashboard-007
    [Test]
    public async Task Agency_sales_belong_to_the_month_in_which_the_customer_bought()
    {
        var agency = await _platform.CreateAgencyAsync("City Cars");
        var stock = await _platform.AddStockAsync(await _platform.CreateManufacturerAsync(), vehicleCount: 1);
        await SellAsync(agency, await ImportAsync(agency, stock, 1), salePrice: 25_000m);
        await ForEachShardAsync(db => db.ImportedVehicles.IgnoreQueryFilters()
            .ExecuteUpdateAsync(v => v.SetProperty(x => x.SoldAt, new DateTime(2025, 11, 30, 23, 59, 59))));

        await AssertOnlySoldInNovember2025Async(_platform.Agency(agency.Token));
    }

    // @BR-dashboard-011 @ADR-dashboard-002
    [Test]
    public async Task Without_one_of_the_shards_there_are_no_agency_figures()
    {
        var (first, second) = await CreateAgenciesOnBothShardsAsync();
        var stock = await _platform.AddStockAsync(await _platform.CreateManufacturerAsync("Acme"), vehicleCount: 2);
        await SellAsync(first, await ImportAsync(first, stock, 1), salePrice: 30_000m);
        await BreakShardOfAsync(second);

        var sales = await _platform.Agency(first.Token).GetAsync<SalesFigures>("api/market/sales");
        var inStock = await _platform.Agency(first.Token).GetAsync<List<CompanyStock>>("api/market/stock");

        Assert.That(sales.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(inStock.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That((await SalesAsync(_platform.Manufacturer(first.Token))).VehiclesSold, Is.EqualTo(1));
    }

    // ---------- Both ----------

    // @BR-dashboard-001
    [Test]
    public async Task Every_account_gets_the_same_figures_and_nobody_gets_them_without_a_login()
    {
        var manufacturer = await _platform.CreateManufacturerAsync("Acme");
        var agency = await _platform.CreateAgencyAsync("City Cars");
        var withoutProfile = await _platform.RegisterAsync(AccountRole.Agency);
        var stock = await _platform.AddStockAsync(manufacturer, vehicleCount: 3);
        await SellAsync(agency, (await ImportAsync(agency, stock, 2)).Take(1), salePrice: 30_000m);
        var tokens = new[] { manufacturer.Token, agency.Token, withoutProfile.Token, await _platform.LoginAsAdminAsync() };

        foreach (var service in new Func<string?, ApiClient>[] { _platform.Manufacturer, _platform.Agency })
        {
            foreach (var path in new[] { "api/market/sales", "api/market/stock" })
            {
                var answers = new List<string>();
                foreach (var token in tokens)
                {
                    answers.Add((await service(token).GetAsync<JsonElement>(path)).Data.GetRawText());
                }

                Assert.That(answers.Distinct().Count(), Is.EqualTo(1), path);
                Assert.That(answers[0], Does.Contain("Acme").Or.Contain("City Cars"), path);
                Assert.That((await service(null).GetAsync<object>(path)).StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized), path);
            }
        }
    }

    // @BR-dashboard-012
    [Test]
    public async Task The_figures_say_nothing_else_about_a_company()
    {
        var agency = await _platform.CreateAgencyAsync("City Cars");
        var stock = await _platform.AddStockAsync(await _platform.CreateManufacturerAsync("Acme"), vehicleCount: 3);
        await SellAsync(agency, (await ImportAsync(agency, stock, 2)).Take(1), salePrice: 30_000m);

        foreach (var client in new[] { _platform.Manufacturer(agency.Token), _platform.Agency(agency.Token) })
        {
            var sales = (await client.GetAsync<JsonElement>("api/market/sales")).Data;
            var inStock = (await client.GetAsync<JsonElement>("api/market/stock")).Data;

            Assert.That(FieldsOf(sales), Is.EquivalentTo(new[] { "vehiclesSold", "salesValue", "top" }));
            Assert.That(FieldsOf(sales.GetProperty("top")[0]), Is.EquivalentTo(new[] { "name", "vehiclesSold", "salesValue" }));
            Assert.That(FieldsOf(inStock[0]), Is.EquivalentTo(new[] { "name", "vehiclesInStock" }));
        }
    }

    // @BR-dashboard-006
    [TestCase("year=9000")]
    [TestCase("year=2025&month=13")]
    [TestCase("month=5")]
    public async Task A_period_that_does_not_exist_is_refused(string period)
    {
        var token = await _platform.LoginAsAdminAsync();

        foreach (var client in new[] { _platform.Manufacturer(token), _platform.Agency(token) })
        {
            var answer = await client.GetAsync<object>($"api/market/sales?{period}");
            Assert.That(answer.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }
    }

    // ---------- Helpers ----------

    private static async Task<SalesFigures> SalesAsync(ApiClient client, string period = "")
    {
        var answer = await client.GetAsync<SalesFigures>($"api/market/sales{period}");
        Assert.That(answer.StatusCode, Is.EqualTo(HttpStatusCode.OK), answer.Message);
        return answer.Data;
    }

    private static async Task<List<CompanyStock>> StockAsync(ApiClient client)
    {
        var answer = await client.GetAsync<List<CompanyStock>>("api/market/stock");
        Assert.That(answer.StatusCode, Is.EqualTo(HttpStatusCode.OK), answer.Message);
        return answer.Data;
    }

    private static async Task AssertOnlySoldInNovember2025Async(ApiClient client)
    {
        Assert.That((await SalesAsync(client, "?year=2025&month=11")).VehiclesSold, Is.EqualTo(1));
        Assert.That((await SalesAsync(client, "?year=2025")).VehiclesSold, Is.EqualTo(1));
        Assert.That((await SalesAsync(client)).VehiclesSold, Is.EqualTo(1));

        var december = await SalesAsync(client, "?year=2025&month=12");
        Assert.That((december.VehiclesSold, december.SalesValue, december.Top.Count), Is.EqualTo((0, 0m, 0)));
    }

    private static IEnumerable<string> FieldsOf(JsonElement item) => item.EnumerateObject().Select(p => p.Name);

    private async Task<List<int>> ImportAsync(TestAccount agency, TestStock stock, int quantity)
    {
        var import = await _platform.Agency(agency.Token).PostAsync<ImportResultDto>("api/imports", new { variantId = stock.VariantId, quantity });
        Assert.That(import.StatusCode, Is.EqualTo(HttpStatusCode.OK), import.Message);
        return import.Data.Vehicles.Select(v => v.Id).ToList();
    }

    private async Task<int> AddCustomerAsync(TestAccount agency) =>
        (await _platform.Agency(agency.Token).PostAsync<int>("api/customers", new { fullName = "Jane Doe" })).Data;

    private async Task SellAsync(TestAccount agency, IEnumerable<int> vehicleIds, decimal salePrice)
    {
        var customerId = await AddCustomerAsync(agency);
        foreach (var id in vehicleIds)
        {
            var sale = await _platform.Agency(agency.Token).PostAsync<object>($"api/inventory/{id}/sell", new { customerId, salePrice });
            Assert.That(sale.StatusCode, Is.EqualTo(HttpStatusCode.OK), sale.Message);
        }
    }

    /// <summary>Two agencies, "First" and "Second", that are stored on different shards.</summary>
    private async Task<(TestAccount First, TestAccount Second)> CreateAgenciesOnBothShardsAsync()
    {
        var resolver = _platform.AgencyApi.Services.GetRequiredService<IShardResolver>();
        var first = await _platform.RegisterAsync(AccountRole.Agency);
        TestAccount second;
        do
        {
            second = await _platform.RegisterAsync(AccountRole.Agency);
        } while (resolver.Resolve(second.TenantId) == resolver.Resolve(first.TenantId));

        foreach (var (account, name) in new[] { (first, "First"), (second, "Second") })
        {
            var profile = await _platform.Agency(account.Token).PostAsync<object>("api/agencies", new { name });
            Assert.That(profile.StatusCode, Is.EqualTo(HttpStatusCode.OK), profile.Message);
        }

        return (first, second);
    }

    private async Task ForEachShardAsync(Func<AgencyDbContext, Task> action)
    {
        var services = _platform.AgencyApi.Services;
        foreach (var shard in services.GetRequiredService<IShardResolver>().AllShards)
        {
            await using var db = services.GetRequiredService<AgencyDbContextFactory>().Create(shard, AnonymousCurrentUser.Instance);
            await action(db);
        }
    }

    private async Task BreakShardOfAsync(TestAccount agency)
    {
        var services = _platform.AgencyApi.Services;
        var shard = services.GetRequiredService<IShardResolver>().Resolve(agency.TenantId);
        await using var db = services.GetRequiredService<AgencyDbContextFactory>().Create(shard, AnonymousCurrentUser.Instance);
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE ImportedVehicles RENAME TO Unreadable");
    }
}
