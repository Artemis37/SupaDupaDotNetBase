using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Payment.Api.Data;
using Payment.Api.Services;
using Shared.Application.Models;
using Shared.Application.Security;
using Shared.Web.Controllers;

namespace Payment.Api.Controllers;

public class ChargeRequest
{
    public int OrderId { get; set; }

    [Range(typeof(decimal), "0.01", "1000000000", ErrorMessage = "Amount must be greater than 0")]
    public decimal Amount { get; set; }
}

/// <summary>A fake payment provider. No money moves; it only records charges.</summary>
[Route("api/payments")]
[Authorize(Roles = Roles.Agency)]
public class PaymentsController : ApiControllerBase
{
    private readonly PaymentDbContext _db;
    private readonly PaymentBehavior _behavior;
    private readonly ICurrentUser _currentUser;
    private readonly IConfiguration _configuration;

    public PaymentsController(PaymentDbContext db, PaymentBehavior behavior, ICurrentUser currentUser, IConfiguration configuration)
    {
        _db = db;
        _behavior = behavior;
        _currentUser = currentUser;
        _configuration = configuration;
    }

    /// <summary>Charges an order. Every call is a new charge, also for the same order.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<OrderPayment>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Charge([FromBody] ChargeRequest request)
    {
        var mode = _behavior.Mode;

        // The delays ignore a caller that hangs up: a real provider doesn't undo a charge because of that.
        if (mode == PaymentMode.Slow)
        {
            await Task.Delay(TimeSpan.FromSeconds(_configuration.GetValue("Payment:SlowSeconds", 5)));
        }

        var payment = new OrderPayment
        {
            AgencyId = _currentUser.TenantId!.Value,
            OrderId = request.OrderId,
            Amount = request.Amount,
            Status = mode == PaymentMode.Decline ? PaymentStatus.Declined : PaymentStatus.Charged,
            CreatedAt = DateTime.UtcNow
        };
        _db.Payments.Add(payment);
        await _db.SaveChangesAsync();

        if (mode == PaymentMode.ChargeThenHang)
        {
            await Task.Delay(TimeSpan.FromSeconds(_configuration.GetValue("Payment:HangSeconds", 30)));
        }

        return Success(payment, $"Payment {payment.Status.ToString().ToLowerInvariant()}");
    }

    /// <summary>The agency's 20 latest charge attempts.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<List<OrderPayment>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetLatest()
    {
        var payments = await _db.Payments.AsNoTracking()
            .Where(p => p.AgencyId == _currentUser.TenantId)
            .OrderByDescending(p => p.Id)
            .Take(20)
            .ToListAsync();

        return Success(payments, "Payments retrieved successfully");
    }
}
