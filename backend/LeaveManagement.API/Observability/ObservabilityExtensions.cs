using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace LeaveManagement.API.Observability;

public static class ObservabilityExtensions
{
    private const string ServiceName = "leave-management-api";
    private const int MetricsIntervalMilliseconds = 15_000;

    /// <summary>
    /// Counts always, but sends traces to Jaeger and metrics to Prometheus only when OBSERVABILITY_ENABLED is true.
    /// </summary>
    public static WebApplicationBuilder AddObservability(this WebApplicationBuilder builder)
    {
        builder.Services.AddSingleton<LeaveMetrics>();

        if (!builder.Configuration.GetValue<bool>("OBSERVABILITY_ENABLED"))
        {
            return builder;
        }

        var tracesEndpoint = new Uri(
            builder.Configuration["OTLP_TRACES_ENDPOINT"] ?? "http://localhost:4319/v1/traces");
        var metricsEndpoint = new Uri(
            builder.Configuration["OTLP_METRICS_ENDPOINT"] ?? "http://localhost:9190/api/v1/otlp/v1/metrics");

        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(ServiceName))
            .WithTracing(tracing => tracing
                .AddAspNetCoreInstrumentation(options =>
                    options.Filter = context => !context.Request.Path.StartsWithSegments("/health"))
                .AddSource("Npgsql", LeaveTraces.SourceName)
                .AddOtlpExporter(options =>
                {
                    options.Endpoint = tracesEndpoint;
                    options.Protocol = OtlpExportProtocol.HttpProtobuf;
                }))
            .WithMetrics(metrics => metrics
                .AddMeter(
                    LeaveMetrics.MeterName,
                    "Microsoft.AspNetCore.Hosting",
                    "Microsoft.EntityFrameworkCore",
                    "Npgsql",
                    "System.Runtime")
                .AddOtlpExporter((options, reader) =>
                {
                    options.Endpoint = metricsEndpoint;
                    options.Protocol = OtlpExportProtocol.HttpProtobuf;
                    reader.PeriodicExportingMetricReaderOptions.ExportIntervalMilliseconds = MetricsIntervalMilliseconds;
                }));

        return builder;
    }
}
