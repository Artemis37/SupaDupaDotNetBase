using Identity.Application.Commands;
using Identity.Application.Dtos;
using Identity.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Shared.Application.Constants;
using Shared.Application.Models;
using Shared.Web.Controllers;
using Shared.Web.Extensions;

namespace Identity.Api.Controllers;

[Route("api/[controller]")]
[AllowAnonymous]
[EnableRateLimiting(ServiceDefaultsExtensions.AuthRateLimitPolicy)]
public class AuthController : ApiControllerBase
{
    /// <summary>Creates a Manufacturer or Agency account. The returned tenantId identifies the manufacturer/agency in the other services.</summary>
    [HttpPost("register")]
    [ProducesResponseType(typeof(ApiResponse<RegisterResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Register([FromBody] RegisterAccountCommand command)
    {
        var result = await Messages.Dispatch(command);
        return FromResult(result, "Account registered successfully");
    }

    [HttpPost("login")]
    [ProducesResponseType(typeof(ApiResponse<LoginResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login([FromBody] LoginQuery query)
    {
        var loginResponse = await Messages.Dispatch(query);

        if (loginResponse == null)
        {
            return Unauthorized(ApiResponse<object>.ErrorResponse(
                "Invalid username or password",
                ErrorCodes.AUTH_INVALID_CREDENTIALS));
        }

        return Success(loginResponse, "Login successful");
    }
}
