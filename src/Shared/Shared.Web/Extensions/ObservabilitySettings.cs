namespace Shared.Web.Extensions;

/// <summary>
/// Where logs, traces and metrics are exported. Bound from the <c>Observability</c> section.
/// </summary>
public sealed class ObservabilitySettings
{
    public const string SectionName = "Observability";

    /// <summary>
    /// OTLP gRPC endpoint of the OpenTelemetry Collector, e.g. <c>http://localhost:14317</c>.
    /// Empty means nothing is exported: logs only go to the console and tracing/metrics are off.
    /// </summary>
    public string? OtlpEndpoint { get; set; }

    /// <summary>
    /// <c>service.name</c> on every log, span and metric. Defaults to the application name in kebab case
    /// (<c>Identity.Api</c> → <c>identity-api</c>).
    /// </summary>
    public string? ServiceName { get; set; }
}
