using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Events;
using Serilog.Sinks.OpenTelemetry;

namespace Shared.Web.Extensions;

/// <summary>
/// Centralized logging, tracing and metrics: Serilog (console + OpenTelemetry sink) and OpenTelemetry .NET
/// tracing/metrics, all exported over OTLP gRPC to the collector in <c>Observability:OtlpEndpoint</c>.
/// Export is batched in the background, so the API keeps working when the collector is down (data is dropped).
/// </summary>
public static class ObservabilityExtensions
{
    private const string ConsoleTemplate =
        "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}";

    /// <summary>
    /// @ADR-hardware-view-005 — response times are counted in groups, from 1 ms to 5 minutes, each 5% wider than the one
    /// before. The standard groups end at 10 seconds, so a slower request would have no real number. APM Server doesn't
    /// store exponential histograms, which would do this by themselves.
    /// </summary>
    private static readonly double[] ResponseTimeGroups =
        [.. Enumerable.Range(0, 260).Select(i => 0.001 * Math.Pow(1.05, i))];

    public static WebApplicationBuilder AddObservability(this WebApplicationBuilder builder)
    {
        var settings = builder.Configuration.GetSection(ObservabilitySettings.SectionName).Get<ObservabilitySettings>()
            ?? new ObservabilitySettings();

        var serviceName = string.IsNullOrWhiteSpace(settings.ServiceName)
            ? builder.Environment.ApplicationName.Replace('.', '-').ToLowerInvariant()
            : settings.ServiceName;
        var serviceVersion = Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "unknown";
        var environment = builder.Environment.EnvironmentName;
        var instanceId = Environment.MachineName;

        Uri? otlpEndpoint = Uri.TryCreate(settings.OtlpEndpoint, UriKind.Absolute, out var uri) ? uri : null;

        // Levels come from the "Serilog" section (MinimumLevel / Override). preserveStaticLogger keeps each
        // host's logger separate, which matters when several services run in one process (integration tests).
        builder.Services.AddSerilog((services, logger) =>
        {
            logger
                .ReadFrom.Configuration(builder.Configuration)
                .ReadFrom.Services(services)
                .Enrich.FromLogContext()
                .WriteTo.Console(outputTemplate: ConsoleTemplate);

            if (otlpEndpoint is not null)
            {
                logger.WriteTo.OpenTelemetry(options =>
                {
                    options.Endpoint = otlpEndpoint.ToString();
                    options.Protocol = OtlpProtocol.Grpc;
                    options.ResourceAttributes = new Dictionary<string, object>
                    {
                        ["service.name"] = serviceName,
                        ["service.version"] = serviceVersion,
                        ["service.instance.id"] = instanceId,
                        ["deployment.environment.name"] = environment
                    };
                });
            }
        }, preserveStaticLogger: true);

        if (otlpEndpoint is null)
        {
            return builder;
        }

        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource
                .AddService(serviceName, serviceVersion: serviceVersion, serviceInstanceId: instanceId)
                .AddAttributes([new KeyValuePair<string, object>("deployment.environment.name", environment)]))
            .WithTracing(tracing => tracing
                .AddAspNetCoreInstrumentation(options => options.Filter = context => !IsNoise(context.Request.Path))
                .AddHttpClientInstrumentation()
                .AddSqlClientInstrumentation()
                .AddOtlpExporter(exporter =>
                {
                    exporter.Endpoint = otlpEndpoint;
                    exporter.Protocol = OtlpExportProtocol.Grpc;
                }))
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation()
                .AddView("http.server.request.duration", new ExplicitBucketHistogramConfiguration { Boundaries = ResponseTimeGroups })
                .AddOtlpExporter((exporter, reader) =>
                {
                    exporter.Endpoint = otlpEndpoint;
                    exporter.Protocol = OtlpExportProtocol.Grpc;
                    // Elastic APM Server stores delta counters/histograms as-is; cumulative ones would need converting.
                    reader.TemporalityPreference = MetricReaderTemporalityPreference.Delta;
                    // The default, 60 seconds, is as long as a whole load test.
                    reader.PeriodicExportingMetricReaderOptions.ExportIntervalMilliseconds = 5000;
                }));

        return builder;
    }

    /// <summary>One log line per request (method, path, status, duration) instead of the framework's chatty logs.</summary>
    public static WebApplication UseObservability(this WebApplication app)
    {
        app.UseSerilogRequestLogging(options =>
        {
            // The middleware defaults to the static Log.Logger, which AddSerilog(preserveStaticLogger) leaves silent.
            options.Logger = app.Services.GetRequiredService<Serilog.ILogger>();
            options.GetLevel = (context, _, exception) =>
                exception is not null || context.Response.StatusCode >= StatusCodes.Status500InternalServerError
                    ? LogEventLevel.Error
                    : IsNoise(context.Request.Path) ? LogEventLevel.Verbose : LogEventLevel.Information;
        });

        return app;
    }

    private static bool IsNoise(PathString path) =>
        path.StartsWithSegments("/swagger") || path.StartsWithSegments("/openapi") || path.StartsWithSegments("/favicon.ico");
}
