# OpenTelemetry, Prometheus และ Jaeger (OpenTelemetry, Prometheus, and Jaeger)

[README](../../../README.th.md#การสังเกตการณ์ระบบ-observability) · [คู่มือฉบับเดินเรื่อง](../concepts.md#ขั้นตอนที่-7-การรับมือข้อผิดพลาด-observability-และการตรวจสอบ) · การสังเกตการณ์และการทดสอบ

## OpenTelemetry, Prometheus Alerts, Grafana และ Jaeger แกะรอยคำขอตั้งแต่ HTTP ผ่าน Kafka จนถึง SignalR ได้อย่างไร?

เพราะการอนุมัติใบลาตอบกลับ HTTP เสร็จก่อนที่ `OutboxPublisher` จะส่งเข้า Kafka และก่อน `LeaveEventConsumer` จะบันทึกการแจ้งเตือน การติดตามแบบ HTTP ทั่วไปจึงขาดตอนกลางทาง หากไม่มี Distributed Tracing และ Metric เฉพาะธุรกิจ การไล่หาว่า Outbox ค้างหรือเกิด Deadlock จะต้องเปิดดู Log ทีละคอนเทนเนอร์

เมื่อตั้งค่า `OBSERVABILITY_ENABLED=true` และ `COMPOSE_PROFILES=monitoring` ใน `.env`:
1. **Distributed Tracing**: `OutboxRepository` บันทึก `Activity.Current?.Id` (W3C `traceparent`) ลง `messaging."OutboxEvents"` จากนั้น `OutboxPublisher` แนบ `traceparent` ไปใน Kafka Header และ `LeaveEventConsumer` เปิด Span ลูก (`MessageTraces.StartProcess`) ทำให้เห็นสายงาน HTTP → SQL → Outbox → Kafka → Notification เป็น **Trace เดียวต่อเนื่อง** ใน Jaeger (`:16687`)
2. **Metrics & Alerts**: OpenTelemetry ส่งเมตริกของ ASP.NET Core, EF Core, Npgsql, Runtime และเมตริกธุรกิจ (`LeaveMetrics`, `NotificationMetrics`, `SharedMetrics`) ผ่าน OTLP ทุก 15 วินาทีไปยัง Prometheus (`:9190`) ซึ่งยัง Scrape `postgres-exporter` กับ `kafka-exporter` ประเมิน Alert 11 กฎ (`docker/prometheus/alerts.yml`) และแสดงผลบน Grafana (`:3301`)

```mermaid
flowchart LR
    API["ASP.NET Core 10 API\nOpenTelemetry SDK"] -->|OTLP HTTP Traces| Jaeger["Jaeger (:16687)\nHTTP -> SQL -> Outbox -> Kafka -> Notify"]
    API -->|OTLP HTTP Metrics 15s| Prom["Prometheus (:9190)\nAlert 11 กฎ"]
    PGExp["postgres-exporter"] -->|Scrape| Prom
    KExp["kafka-exporter"] -->|Scrape| Prom
    Prom --> Graf["Grafana (:3301)\nhealth.json dashboard"]
```

## การทำงานในโปรเจกต์นี้

[ObservabilityExtensions.cs · L17–55](../../../backend/LeaveManagement.API/Observability/ObservabilityExtensions.cs#L17-L55)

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

เส้นทาง `/health` ถูกกรองออกจาก Trace เพื่อไม่ให้ Healthcheck ทุก 30 วินาทีของ Docker ล้นหน้า Jaeger และ `OutboxPublisher` ครอบการโพลทุก 1 วินาทีด้วย `SuppressInstrumentationScope.Begin()` โดยเปิด Trace เฉพาะตอนส่งอีเวนต์จริง

[MessageTraces.cs · L6–27](../../../backend/Modules/LeaveManagement.Shared/Observability/MessageTraces.cs#L6-L27)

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

ตัวนับความผิดพลาดที่เกิดนาน ๆ ครั้ง (`leave.expiry.failures`, `leave.transaction.retries`, `leave.events.dead_lettered`) ถูกสร้างเป็น **Observable Counter** เพื่อให้มีค่าเริ่มต้น `0` ตั้งแต่เปิดเครื่อง ทำให้สูตร `increase(...[1h]) > 0` ใน Prometheus จับความผิดพลาดครั้งแรกได้ทันที

## จะเกิดอะไรขึ้นเมื่อเกิดข้อผิดพลาด?

- **ฟีเจอร์เสริม (Configured / Optional)**: ค่าเริ่มต้นคือ `OBSERVABILITY_ENABLED=false` และไม่ได้เปิด Profile `monitoring` จึงไม่มี OTLP Exporter ทำงาน
- **Alert ส่งเข้า Mailpit เป็นค่าเริ่มต้น**: Prometheus ประเมินกฎใน `docker/prometheus/alerts.yml` และ Alertmanager ส่งทางอีเมล ค่าเริ่มต้นถึงแค่ Mailpit (`http://localhost:8025`) หากต้องการผู้รับจริงให้ตั้ง `ALERTMANAGER_CONFIG`
- **ยังไม่มีระบบรวม Log (ข้อจำกัดที่ทราบ)**: Log ออกทาง stdout ของคอนเทนเนอร์ (`docker compose logs`) ยังไม่มี Loki หรือ Grafana Alloy ใน `docker-compose.yml`

## วิธีตรวจสอบ

ทดสอบกฎ Alert ทั้ง 11 ข้อ (ทั้งกรณีปกติและกรณีแจ้งเตือน) ด้วย `promtool`:

```bash
docker run --rm -v "${PWD}/docker/prometheus:/rules:ro" --entrypoint promtool prom/prometheus:v3.2.1 test rules /rules/alerts.test.yml
```

ผลลัพธ์ที่คาดหวัง: แสดง `SUCCESS` สำหรับทุกกรณี ดูรายละเอียด Alert ทั้งหมดได้ที่ [คู่มือปฏิบัติการ Observability และ Alerts](../observability/operations-and-alerts.md)

หัวข้อที่เกี่ยวข้อง · [Transactional Outbox](transactional-outbox.md) · [คู่มือปฏิบัติการ Observability และ Alerts](../observability/operations-and-alerts.md)

---

ก่อนหน้า · [Health Checks และการสลับเครื่องเมื่อล่ม](health-checks-and-failover.md) · ถัดไป · [Testcontainers และ Architecture Tests](testcontainers-and-architecture-tests.md)
