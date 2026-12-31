# OpenTelemetry, Prometheus, and Jaeger

[README](../../README.md#observability) · [Guide](../concepts.md#step-7-failure-handling-observability-and-verification) · Observability & Testing

## How do OpenTelemetry, Prometheus alerts, Grafana, and Jaeger trace a request from HTTP through Kafka to SignalR?

Because a manager's approval finishes its HTTP response before `OutboxPublisher` sends the event to Kafka and `LeaveEventConsumer` saves the notification, ordinary HTTP tracing stops halfway through the journey. Without cross-boundary tracing and custom metrics, diagnosing a stuck outbox or rising deadlocks requires digging through logs across four containers.

When `OBSERVABILITY_ENABLED=true` and `COMPOSE_PROFILES=monitoring` are set in `.env`:
1. **Distributed Tracing**: `OutboxRepository` captures `Activity.Current?.Id` (W3C `traceparent`) in `messaging."OutboxEvents"`. `OutboxPublisher` attaches `traceparent` as a Kafka header, and `LeaveEventConsumer` starts a child span (`MessageTraces.StartProcess`)—stitching HTTP → SQL → Outbox → Kafka → Notification into **one continuous trace** in Jaeger (`:16687`).
2. **Metrics & Alerts**: OpenTelemetry pushes ASP.NET Core, EF Core, Npgsql, runtime, and custom business metrics (`LeaveMetrics`, `NotificationMetrics`, `SharedMetrics`) via OTLP every 15 seconds to Prometheus (`:9190`), which also scrapes `postgres-exporter` and `kafka-exporter`, evaluates 11 alert rules (`docker/prometheus/alerts.yml`), and feeds the provisioned Grafana dashboard (`:3301`).

```mermaid
flowchart LR
    API["ASP.NET Core 10 API\nOpenTelemetry SDK"] -->|OTLP HTTP Traces| Jaeger["Jaeger (:16687)\nHTTP -> SQL -> Outbox -> Kafka -> Notify"]
    API -->|OTLP HTTP Metrics 15s| Prom["Prometheus (:9190)\n11 alert rules"]
    PGExp["postgres-exporter"] -->|Scrape| Prom
    KExp["kafka-exporter"] -->|Scrape| Prom
    Prom --> Graf["Grafana (:3301)\nhealth.json dashboard"]
```

## How the project implements it

[ObservabilityExtensions.cs · L17–55](../../backend/LeaveManagement.API/Observability/ObservabilityExtensions.cs#L17-L55)

```csharp
    public static WebApplicationBuilder AddObservability(this WebApplicationBuilder builder)
    {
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
                .AddSource("Npgsql", Telemetry.Name)
                .AddOtlpExporter(options =>
                {
                    options.Endpoint = tracesEndpoint;
                    options.Protocol = OtlpExportProtocol.HttpProtobuf;
                }))
            .WithMetrics(metrics => metrics
                .AddMeter(
                    Telemetry.Name,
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
```

`/health` requests are filtered out of traces so Docker's 30-second healthcheck does not flood Jaeger with noise. Similarly, `OutboxPublisher` wraps its 1-second polling check in `SuppressInstrumentationScope.Begin()` and re-enables tracing only when an actual event is published.

[MessageTraces.cs · L6–27](../../backend/Modules/LeaveManagement.Shared/Observability/MessageTraces.cs#L6-L27)

```csharp
public static class MessageTraces
{
    public const string Header = "traceparent";

    private static readonly ActivitySource Source = new(Telemetry.Name);

    public static Activity? StartPublish(string eventType, string? traceParent)
    {
        return Start($"publish {eventType}", ActivityKind.Producer, traceParent);
    }

    public static Activity? StartProcess(string? traceParent)
    {
        return Start("notify", ActivityKind.Consumer, traceParent);
    }

    private static Activity? Start(string name, ActivityKind kind, string? traceParent)
    {
        ActivityContext.TryParse(traceParent, null, out var parent);
        return Source.StartActivity(name, kind, parent);
    }
}
```

Rare failure counters (`leave.expiry.failures`, `leave.transaction.retries`, `leave.events.dead_lettered`) are implemented as **observable counters** so Prometheus scrapes them at `0` from startup—ensuring `increase(...[1h]) > 0` fires on the very first failure rather than ignoring the 0→1 transition.

## What happens when it fails?

- **Configured but optional**: By default `OBSERVABILITY_ENABLED=false` and the `monitoring` Compose profile is inactive; zero OTLP exporters are registered.
- **Alerts go to Mailpit by default**: Prometheus evaluates the rules in `docker/prometheus/alerts.yml` and Alertmanager sends them by email. Out of the box they only reach Mailpit (`http://localhost:8025`); set `ALERTMANAGER_CONFIG` for real receivers.
- **No centralized log aggregator (known limitation)**: Logs go to container stdout (`docker compose logs`); there is no Loki or Grafana Alloy in `docker-compose.yml`.

## What to check

Validate all 11 Prometheus alert rules (both quiet and firing scenarios) using `promtool`:

```bash
docker run --rm -v "${PWD}/docker/prometheus:/rules:ro" --entrypoint promtool prom/prometheus:v3.2.1 test rules /rules/alerts.test.yml
```

Expected result: `SUCCESS` for all quiet and firing alert test cases. See [Observability & Alerts Runbook](../observability/operations-and-alerts.md) for the full alert catalog.

Related · [Transactional Outbox](transactional-outbox.md) · [Observability & Alerts Runbook](../observability/operations-and-alerts.md)

---

Previous · [Health Checks and Failover](health-checks-and-failover.md) · Next · [Testcontainers and Architecture Tests](testcontainers-and-architecture-tests.md)
