using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace Shared.Web.Security;

/// <summary>
/// Forwards the incoming request's <c>Authorization</c> header on outgoing service-to-service calls,
/// so the called service sees the same caller (role and tenant).
/// </summary>
public sealed class ForwardAuthorizationHandler : DelegatingHandler
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public ForwardAuthorizationHandler(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var authorization = _httpContextAccessor.HttpContext?.Request.Headers[HeaderNames.Authorization].ToString();

        if (!string.IsNullOrEmpty(authorization) && request.Headers.Authorization == null)
        {
            request.Headers.TryAddWithoutValidation(HeaderNames.Authorization, authorization);
        }

        return base.SendAsync(request, cancellationToken);
    }
}
