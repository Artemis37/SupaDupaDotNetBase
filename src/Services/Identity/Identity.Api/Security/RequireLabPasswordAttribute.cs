using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Shared.Application.Constants;
using Shared.Application.Models;

namespace Identity.Api.Security;

/// <summary>
/// Lets a request through when its <see cref="HeaderName"/> header has the password of the Lab, without a login: a new system
/// has no admin yet who could make the first one. A service without the <see cref="SettingName"/> setting refuses everything.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequireLabPasswordAttribute : Attribute, IAuthorizationFilter
{
    public const string SettingName = "LabPassword";
    public const string HeaderName = "X-Lab-Password";

    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var expected = context.HttpContext.RequestServices.GetRequiredService<IConfiguration>()[SettingName];
        if (string.IsNullOrEmpty(expected))
        {
            Refuse(context, "This service has no Lab password in its settings.");
            return;
        }

        var given = context.HttpContext.Request.Headers[HeaderName].ToString();
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(given), Encoding.UTF8.GetBytes(expected)))
        {
            Refuse(context, "The Lab password is wrong.");
        }
    }

    private static void Refuse(AuthorizationFilterContext context, string message)
    {
        context.Result = new ObjectResult(ApiResponse<object>.ErrorResponse(message, ErrorCodes.FORBIDDEN))
        {
            StatusCode = StatusCodes.Status403Forbidden
        };
    }
}
