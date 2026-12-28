using System.Net;
using IntegrationTests.Infrastructure;
using Payment.Api.Data;
using Payment.Api.Services;

namespace IntegrationTests;

[TestFixture]
public class PaymentTests
{
    private TestPlatform _platform;

    [SetUp]
    public void SetUp() => _platform = new TestPlatform();

    [TearDown]
    public async Task TearDown() => await _platform.DisposeAsync();

    [Test]
    public async Task Admin_decides_whether_charges_are_approved_or_declined()
    {
        var agency = _platform.Payments((await _platform.CreateAgencyAsync()).Token);
        var admin = _platform.Payments(await _platform.LoginAsAdminAsync());

        var approved = await agency.PostAsync<OrderPayment>("api/payments", new { orderId = 1, amount = 100m });
        Assert.That(approved.StatusCode, Is.EqualTo(HttpStatusCode.OK), approved.Message);
        Assert.That(approved.Data.Status, Is.EqualTo(PaymentStatus.Charged));

        var change = await admin.PutAsync<object>("api/payment-mode", new { mode = PaymentMode.Decline });
        Assert.That(change.StatusCode, Is.EqualTo(HttpStatusCode.OK), change.Message);
        Assert.That((await admin.GetAsync<PaymentMode>("api/payment-mode")).Data, Is.EqualTo(PaymentMode.Decline));

        var declined = await agency.PostAsync<OrderPayment>("api/payments", new { orderId = 2, amount = 100m });
        Assert.That(declined.Data.Status, Is.EqualTo(PaymentStatus.Declined));

        var mine = await agency.GetAsync<List<OrderPayment>>("api/payments");
        Assert.That(mine.Data.Select(p => p.OrderId), Is.EqualTo(new[] { 2, 1 }));
    }

    [Test]
    public async Task Agency_cannot_change_the_mode_and_sees_only_its_own_payments()
    {
        var first = _platform.Payments((await _platform.CreateAgencyAsync()).Token);
        var second = _platform.Payments((await _platform.CreateAgencyAsync()).Token);
        await first.PostAsync<OrderPayment>("api/payments", new { orderId = 1, amount = 100m });

        Assert.That((await second.GetAsync<List<OrderPayment>>("api/payments")).Data, Is.Empty);
        Assert.That((await second.PutAsync<object>("api/payment-mode", new { mode = PaymentMode.Decline })).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }
}
