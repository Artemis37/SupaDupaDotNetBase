using System.Net;
using Agency.Application.Dtos;
using IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Payment.Api.Data;
using Payment.Api.Services;
using Sales.Api.Data;
using Shared.Application.Models;

namespace IntegrationTests;

/// <summary>A sale crosses three services: Sales (the order), Agency (the vehicle) and Payment (the money).</summary>
[TestFixture]
public class SalesTests
{
    private TestPlatform _platform;
    private string _token;
    private int _vehicleId;
    private int _customerId;

    [SetUp]
    public async Task SetUp()
    {
        _platform = new TestPlatform();
        var stock = await _platform.AddStockAsync(await _platform.CreateManufacturerAsync(), vehicleCount: 1);
        _token = (await _platform.CreateAgencyAsync()).Token;
        var agency = _platform.Agency(_token);
        _vehicleId = (await agency.PostAsync<ImportResultDto>("api/imports", new { variantId = stock.VariantId, quantity = 1 })).Data.Vehicles.Single().Id;
        _customerId = (await agency.PostAsync<int>("api/customers", new { fullName = "Jane Doe" })).Data;
    }

    [TearDown]
    public async Task TearDown() => await _platform.DisposeAsync();

    [Test]
    public async Task Sale_charges_the_customer_and_marks_the_vehicle_sold()
    {
        var order = await PlaceOrderAsync();

        Assert.That(order.Status, Is.EqualTo(OrderStatus.Completed), order.FailureReason);
        Assert.That(await GetVehicleStatusAsync(), Is.EqualTo("Sold"));
        var payment = (await GetPaymentsAsync()).Single();
        Assert.That(payment.Id, Is.EqualTo(order.PaymentId));
        Assert.That(payment.Amount, Is.EqualTo(30_000m));

        var orders = await _platform.Sales(_token).GetAsync<PagedResult<Order>>("api/orders");
        Assert.That(orders.Data.Items.Single().Id, Is.EqualTo(order.Id));
    }

    [Test]
    public async Task Vehicle_that_is_already_sold_is_not_charged_again()
    {
        await PlaceOrderAsync();

        var second = await PlaceOrderAsync();

        Assert.That(second.Status, Is.EqualTo(OrderStatus.Failed));
        Assert.That(second.FailureReason, Does.Contain("not in stock"));
        Assert.That(await GetPaymentsAsync(), Has.Count.EqualTo(1));
    }

    // @BR-platform-ui-015
    // @ADR-platform-ui-003
    [Test]
    public async Task Orders_are_paged_newest_first_and_can_be_filtered_by_status()
    {
        var agencyId = (await _platform.Agency(_token).GetAsync<AgencyDto>("api/agencies/me")).Data.Id;
        var ids = await AddOrdersAsync(agencyId, 12);
        await AddOrdersAsync(Guid.NewGuid(), 3);
        var sales = _platform.Sales(_token);

        var first = (await sales.GetAsync<PagedResult<Order>>("api/orders")).Data;
        var second = (await sales.GetAsync<PagedResult<Order>>("api/orders?pageNumber=2")).Data;
        var failed = (await sales.GetAsync<PagedResult<Order>>("api/orders?status=Failed&pageSize=100")).Data;

        var newestFirst = Enumerable.Reverse(ids).ToList();
        Assert.That(first.Items.Select(o => o.Id), Is.EqualTo(newestFirst.Take(10)));
        Assert.That((first.TotalCount, first.PageNumber, first.PageSize), Is.EqualTo((12, 1, 10)));
        Assert.That(second.Items.Select(o => o.Id), Is.EqualTo(newestFirst.Skip(10)));
        Assert.That(second.TotalCount, Is.EqualTo(12));
        Assert.That(failed.Items.Select(o => o.Status), Is.All.EqualTo(OrderStatus.Failed));
        Assert.That((failed.Items.Count, failed.TotalCount), Is.EqualTo((4, 4)));
    }

    [TestCase("pageSize=0")]
    [TestCase("pageSize=101")]
    [TestCase("pageNumber=0")]
    public async Task Order_page_outside_the_limits_is_refused(string query)
    {
        var response = await _platform.Sales(_token).GetAsync<object>($"api/orders?{query}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    // @BR-platform-ui-011
    // @BR-platform-ui-015
    [Test]
    public async Task Customer_with_only_a_failed_order_can_be_deleted_and_the_order_stays()
    {
        await SetPaymentModeAsync(PaymentMode.Decline);
        var order = await PlaceOrderAsync();
        Assert.That(order.Status, Is.EqualTo(OrderStatus.Failed));

        var delete = await _platform.Agency(_token).DeleteAsync<object>($"api/customers/{_customerId}");

        Assert.That(delete.StatusCode, Is.EqualTo(HttpStatusCode.OK), delete.Message);
        var orders = (await _platform.Sales(_token).GetAsync<PagedResult<Order>>("api/orders")).Data.Items;
        Assert.That(orders.Single().CustomerId, Is.EqualTo(_customerId));
    }

    // The next two pin down known problems (docs/technical/known-problems.md). Change them when a pattern fixes the problem.

    [Test, Category("KnownProblem")]
    public async Task Declined_payment_leaves_the_vehicle_reserved()
    {
        await SetPaymentModeAsync(PaymentMode.Decline);

        var order = await PlaceOrderAsync();

        Assert.That(order.Status, Is.EqualTo(OrderStatus.Failed));
        Assert.That(await GetVehicleStatusAsync(), Is.EqualTo("Reserved"));
    }

    [Test, Category("KnownProblem")]
    public async Task Payment_timeout_fails_the_order_although_the_customer_was_charged()
    {
        await SetPaymentModeAsync(PaymentMode.ChargeThenHang);

        var order = await PlaceOrderAsync();

        Assert.That(order.Status, Is.EqualTo(OrderStatus.Failed));
        Assert.That((await GetPaymentsAsync()).Single().Status, Is.EqualTo(PaymentStatus.Charged));
        Assert.That(await GetVehicleStatusAsync(), Is.EqualTo("Reserved"));
    }

    /// <summary>Writes orders straight to the Sales database: every third one failed. Returns their ids, oldest first.</summary>
    private async Task<List<int>> AddOrdersAsync(Guid agencyId, int count)
    {
        await using var scope = _platform.SalesApi.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SalesDbContext>();
        var orders = Enumerable.Range(1, count).Select(number => new Order
        {
            AgencyId = agencyId,
            ImportedVehicleId = number,
            CustomerId = number,
            Amount = 1_000m,
            Status = number % 3 == 0 ? OrderStatus.Failed : OrderStatus.Completed,
            CreatedAt = DateTime.UtcNow
        }).ToList();

        foreach (var order in orders)
        {
            db.Orders.Add(order);
            await db.SaveChangesAsync();
        }

        return orders.Select(o => o.Id).ToList();
    }

    private async Task<Order> PlaceOrderAsync()
    {
        var response = await _platform.Sales(_token).PostAsync<Order>(
            "api/orders", new { importedVehicleId = _vehicleId, customerId = _customerId, amount = 30_000m });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), response.Message);
        return response.Data;
    }

    private async Task SetPaymentModeAsync(PaymentMode mode)
    {
        var admin = await _platform.LoginAsAdminAsync();
        var response = await _platform.Payments(admin).PutAsync<object>("api/payment-mode", new { mode });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), response.Message);
    }

    private async Task<List<OrderPayment>> GetPaymentsAsync() =>
        (await _platform.Payments(_token).GetAsync<List<OrderPayment>>("api/payments")).Data;

    private async Task<string> GetVehicleStatusAsync() =>
        (await _platform.Agency(_token).GetAsync<PagedResult<InventoryItemDto>>("api/inventory")).Data.Items.Single().Status.ToString();
}
