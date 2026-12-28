using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Payment.Api.Services;
using Shared.Application.Models;
using Shared.Application.Security;
using Shared.Web.Controllers;

namespace Payment.Api.Controllers;

public class PaymentModeRequest
{
    [EnumDataType(typeof(PaymentMode))]
    public PaymentMode Mode { get; set; }
}

[Route("api/payment-mode")]
[Authorize(Roles = Roles.Admin)]
public class PaymentModeController : ApiControllerBase
{
    private readonly PaymentBehavior _behavior;

    public PaymentModeController(PaymentBehavior behavior)
    {
        _behavior = behavior;
    }

    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<PaymentMode>), StatusCodes.Status200OK)]
    public IActionResult Get() => Success(_behavior.Mode, "Payment mode retrieved successfully");

    /// <summary>Makes the fake provider approve, decline, answer slowly, or charge and then hang.</summary>
    [HttpPut]
    [ProducesResponseType(typeof(ApiResponse<PaymentMode>), StatusCodes.Status200OK)]
    public IActionResult Set([FromBody] PaymentModeRequest request)
    {
        _behavior.Mode = request.Mode;
        return Success(_behavior.Mode, $"Payment mode is now {_behavior.Mode}");
    }
}
