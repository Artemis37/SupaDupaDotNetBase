using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Shared.Application.Security;

namespace Shared.Web.Security;

/// <summary>
/// Reads the caller from the validated JWT of the current HTTP request.
/// </summary>
public sealed class HttpCurrentUser : ICurrentUser
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public HttpCurrentUser(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    private ClaimsPrincipal? User => _httpContextAccessor.HttpContext?.User;

    public bool IsAuthenticated => User?.Identity?.IsAuthenticated == true;

    public int? AccountId => int.TryParse(User?.FindFirstValue(ClaimNames.Subject), out var id) ? id : null;

    public Guid? TenantId => Guid.TryParse(User?.FindFirstValue(ClaimNames.TenantId), out var id) ? id : null;

    public string? Role => User?.FindFirstValue(ClaimNames.Role);
}
