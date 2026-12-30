using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Shared.Application.Models;
using Shared.Application.Security;

namespace Shared.Web.Controllers;

public class WipeRequest
{
    [Required(ErrorMessage = "The wipe password is required")]
    public string Password { get; set; } = string.Empty;
}

// @ADR-main-control-001 @BR-main-control-004
/// <summary>Lets the admin delete all data of this service. A service with a database has its own version.</summary>
[Route("api/wipe")]
[Authorize(Roles = Roles.Admin)]
public abstract class WipeControllerBase : ApiControllerBase
{
    // @ADR-main-control-003
    /// <summary>Guards against a mistaken click. It is no secret: other people are kept out by the admin login.</summary>
    public const string WipePassword = "Password@1";

    protected abstract Task WipeAsync();

    // @BR-main-control-001 @BR-main-control-002
    /// <summary>Deletes every row of this service, for good. Needs the wipe password.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Wipe([FromBody] WipeRequest request)
    {
        if (request.Password != WipePassword)
        {
            return Failure("The wipe password is wrong. Nothing was deleted.");
        }

        await WipeAsync();

        HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(GetType())
            .LogWarning("All data was wiped by {Username}", User.Identity?.Name);
        return Success(true, "All data deleted");
    }
}
