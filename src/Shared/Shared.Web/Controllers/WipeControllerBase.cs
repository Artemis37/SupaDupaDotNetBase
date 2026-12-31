using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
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
    /// <summary>
    /// The setting with the wipe password. It guards against a mistaken click; other people are kept out by the admin login.
    /// A service without this setting can't be wiped.
    /// </summary>
    public const string WipePasswordSetting = "WipePassword";

    protected abstract Task WipeAsync();

    // @BR-main-control-001 @BR-main-control-002
    /// <summary>Deletes every row of this service, for good. Needs the wipe password.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Wipe([FromBody] WipeRequest request)
    {
        var wipePassword = HttpContext.RequestServices.GetRequiredService<IConfiguration>()[WipePasswordSetting];
        if (string.IsNullOrEmpty(wipePassword))
        {
            return Failure("This service has no wipe password in its settings. Nothing was deleted.");
        }

        if (request.Password != wipePassword)
        {
            return Failure("The wipe password is wrong. Nothing was deleted.");
        }

        await WipeAsync();

        HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(GetType())
            .LogWarning("All data was wiped by {Username}", User.Identity?.Name);
        return Success(true, "All data deleted");
    }
}
