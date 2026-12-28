using System.ComponentModel.DataAnnotations;
using LoadTest.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shared.Application.Models;
using Shared.Application.Security;
using Shared.Web.Controllers;

namespace LoadTest.Api.Controllers;

public class SetModeRequest
{
    [Required]
    public bool? Enabled { get; set; }
}

public class SetLimitsRequest
{
    /// <summary>Only the limits to change. The others keep their current value.</summary>
    [Required, MinLength(1)]
    public List<HardwareLimit> Limits { get; set; } = [];
}

// @BR-admin-load-test-001
[Route("api/load-test-mode")]
[Authorize(Roles = Roles.Admin)]
public class LoadTestModeController : ApiControllerBase
{
    private readonly ModeSwitch _mode;

    public LoadTestModeController(ModeSwitch mode)
    {
        _mode = mode;
    }

    /// <summary>Restarts both stacks in or out of load-test mode. GET api/load-tests shows when it is done.</summary>
    [HttpPut]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status202Accepted)]
    public async Task<IActionResult> Set([FromBody] SetModeRequest request)
    {
        await _mode.SetEnabledAsync(request.Enabled!.Value);
        return Accepted(ApiResponse<object>.SuccessResponse(true, "Load-test mode is changing"));
    }

    [HttpPut("limits")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status202Accepted)]
    public async Task<IActionResult> SetLimits([FromBody] SetLimitsRequest request)
    {
        await _mode.SetLimitsAsync(request.Limits);
        return Accepted(ApiResponse<object>.SuccessResponse(true, "Hardware limits are changing"));
    }
}
