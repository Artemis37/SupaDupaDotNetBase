using System.Diagnostics.Metrics;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using Shared.Web.Extensions;

namespace Shared.Tests.Observability;

public class ResponseTimeTests
{
    // @BR-hardware-view-005 — a request of 55 seconds is shown as 55 seconds, not as "more than 10".
    [TestCase(0.05)]
    [TestCase(9)]
    [TestCase(55)]
    public async Task A_response_time_is_measured_precisely(double seconds)
    {
        var builder = WebApplication.CreateBuilder();
        // Nothing listens there. The APIs drop what they can't send.
        builder.Configuration.AddInMemoryCollection([new("Observability:OtlpEndpoint", "http://127.0.0.1:1")]);
        builder.AddObservability();
        var exporter = new LongestResponseTime();
        builder.Services.ConfigureOpenTelemetryMeterProvider(metrics =>
            metrics.AddReader(new BaseExportingMetricReader(exporter)));
        await using var app = builder.Build();
        var provider = app.Services.GetRequiredService<MeterProvider>();

        using var meter = new Meter("Microsoft.AspNetCore.Hosting");
        meter.CreateHistogram<double>("http.server.request.duration", "s").Record(seconds);
        provider.ForceFlush(5000);

        Assert.That(exporter.Seconds, Is.EqualTo(seconds).Within(5).Percent);
    }

    /// <summary>The upper end of the highest group that has a request in it, which is what p99 is based on.</summary>
    private sealed class LongestResponseTime : BaseExporter<Metric>
    {
        public double? Seconds { get; private set; }

        public override ExportResult Export(in Batch<Metric> batch)
        {
            foreach (var metric in batch)
            {
                if (metric.Name != "http.server.request.duration")
                {
                    continue;
                }

                foreach (ref readonly var point in metric.GetMetricPoints())
                {
                    foreach (var bucket in point.GetHistogramBuckets())
                    {
                        Seconds = bucket.BucketCount > 0 ? bucket.ExplicitBound : Seconds;
                    }
                }
            }

            return ExportResult.Success;
        }
    }
}
