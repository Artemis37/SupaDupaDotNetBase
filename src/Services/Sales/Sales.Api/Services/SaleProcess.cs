using Sales.Api.Data;
using Shared.Application.Exceptions;

namespace Sales.Api.Services;

/// <summary>
/// Sells one vehicle in three calls: reserve it (Agency), charge the customer (Payment), mark it sold (Agency).
/// Deliberately naive: a failed step stops the sale and undoes nothing. See docs/technical/known-problems.md.
/// </summary>
public class SaleProcess
{
    private readonly SalesDbContext _db;
    private readonly AgencyClient _agency;
    private readonly PaymentClient _payment;
    private readonly ILogger<SaleProcess> _logger;

    public SaleProcess(SalesDbContext db, AgencyClient agency, PaymentClient payment, ILogger<SaleProcess> logger)
    {
        _db = db;
        _agency = agency;
        _payment = payment;
        _logger = logger;
    }

    public async Task RunAsync(Order order)
    {
        order.Status = OrderStatus.Pending;
        order.CreatedAt = DateTime.UtcNow;
        _db.Orders.Add(order);
        await _db.SaveChangesAsync();

        try
        {
            order.FailureReason = await RunStepsAsync(order);
        }
        catch (ExternalServiceUnavailableException ex)
        {
            order.FailureReason = ex.Message;
        }

        if (order.FailureReason == null)
        {
            order.Status = OrderStatus.Completed;
            order.CompletedAt = DateTime.UtcNow;
        }
        else
        {
            order.Status = OrderStatus.Failed;
            _logger.LogWarning("Order {OrderId} failed: {FailureReason}", order.Id, order.FailureReason);
        }

        await _db.SaveChangesAsync();
    }

    /// <summary>Returns why the sale failed, or null when every step succeeded.</summary>
    private async Task<string?> RunStepsAsync(Order order)
    {
        var reserve = await _agency.ReserveAsync(order.ImportedVehicleId, order.Id);
        if (reserve.IsFailure)
        {
            return reserve.Error;
        }

        var payment = await _payment.ChargeAsync(order.Id, order.Amount);
        if (payment.IsFailure)
        {
            return payment.Error;
        }

        order.PaymentId = payment.Value.Id;
        if (payment.Value.Status != "Charged")
        {
            return $"Payment {payment.Value.Status.ToLowerInvariant()}";
        }

        var sell = await _agency.SellAsync(order.ImportedVehicleId, order.Id, order.CustomerId, order.Amount);
        return sell.IsFailure ? sell.Error : null;
    }
}
