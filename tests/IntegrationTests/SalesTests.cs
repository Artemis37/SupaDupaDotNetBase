using System.Net;
using Agency.Application.Dtos;
using IntegrationTests.Infrastructure;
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

        var orders = await _platform.Sales(_token).GetAsync<List<Order>>("api/orders");
        Assert.That(orders.Data.Single().Id, Is.EqualTo(order.Id));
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
