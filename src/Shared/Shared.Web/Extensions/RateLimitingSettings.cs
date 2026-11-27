namespace Shared.Web.Extensions;

public class RateLimitingSettings
{
    public const string SectionName = "RateLimiting";

    public bool Enabled { get; set; } = true;

    /// <summary>Requests per minute per client across all endpoints.</summary>
    public int GlobalPermitLimit { get; set; } = 100;

    /// <summary>Login/register attempts per client per <see cref="AuthWindowMinutes"/>.</summary>
    public int AuthPermitLimit { get; set; } = 5;

    public int AuthWindowMinutes { get; set; } = 15;

    /// <summary>Requests per minute per client on API endpoints.</summary>
    public int ApiPermitLimit { get; set; } = 1000;
}
