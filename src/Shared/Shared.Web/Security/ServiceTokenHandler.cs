using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Shared.Application.Security;

namespace Shared.Web.Security;

/// <summary>
/// Signs outgoing calls with a short-lived <see cref="Roles.Service"/> token, for work that no user started.
/// Possible because every service holds the same JWT signing key.
/// </summary>
public sealed class ServiceTokenHandler : DelegatingHandler
{
    private readonly JwtSettings _jwt;

    public ServiceTokenHandler(IOptions<JwtSettings> jwt)
    {
        _jwt = jwt.Value;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(new[] { new Claim(ClaimNames.Role, Roles.Service) }),
            Expires = DateTime.UtcNow.AddMinutes(1),
            Issuer = _jwt.Issuer,
            Audience = _jwt.Audience,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwt.SecretKey)), SecurityAlgorithms.HmacSha256)
        });
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return base.SendAsync(request, cancellationToken);
    }
}
