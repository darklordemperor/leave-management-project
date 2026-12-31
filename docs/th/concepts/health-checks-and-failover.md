# Health Checks และการสลับเครื่องเมื่อล่ม (Health Checks and Failover)

[README](../../../README.th.md#health-check-endpoints) · [คู่มือฉบับเดินเรื่อง](../concepts.md#ขั้นตอนที่-7-การรับมือข้อผิดพลาด-observability-และการตรวจสอบ) · โครงสร้างพื้นฐานและ Reverse Proxy

## `/health`, `/health/live`, `/health/ready` และ `proxy_next_upstream` ของ Nginx รับมือเมื่อ Replica หนึ่งล่มได้อย่างไร?

เมื่อ API Replica ตัวหนึ่งค้างหรือรีสตาร์ต ระบบควบคุมต้องแยกให้ออกระหว่าง "โปรเซสยังทำงานอยู่" กับ "โปรเซสเชื่อมต่อ PostgreSQL ได้พร้อมรับงาน" ขณะเดียวกัน Nginx ต้องข้ามเครื่องที่ล่มไปหาอีกเครื่องให้เร็วที่สุด โดยไม่ส่งคำขอเขียนข้อมูลซ้ำหากเครื่องแรกเริ่มประมวลผลไปแล้ว

API เปิด Health Endpoint 3 เส้น (`/health`, `/health/live`, `/health/ready`) และ Nginx ตั้งค่า `proxy_connect_timeout 300ms` ร่วมกับ `proxy_next_upstream error timeout` (คำขอที่ไม่ Idempotent เช่น POST/PATCH จะไม่ถูกส่งซ้ำหากส่งเข้าเครื่องแรกไปแล้ว)

```mermaid
flowchart TD
    Req["คำขอที่เข้ามา"] --> Nginx["Nginx upstream backend\nconnect_timeout=300ms\nmax_fails=1 fail_timeout=5s"]
    Nginx -->|ลองส่ง Replica #1| R1{"Replica #1\nตอบรับการเชื่อมต่อ?"}
    R1 -->|TCP error / เกิน 300ms| R2["สลับไป Replica #2"]
    R1 -->|เชื่อมต่อและเริ่มทำแล้ว| Resp["คืนผลลัพธ์\n(ไม่ส่งซ้ำ)"]
    R2 --> Resp
    Docker["Docker Healthcheck"] --> H["GET /health\nตรวจ App + NpgSql"]
```

## การทำงานในโปรเจกต์นี้

[Program.cs · L35–70](../../../backend/LeaveManagement.API/Program.cs#L35-L70)

```csharp
builder.Services.AddHealthChecks()
    .AddNpgSql(
        connectionString,
        name: "postgres",
        tags: ["db", "ready"]
    );

var app = builder.Build();

if (app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Docker"))
{
    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<LeaveManagementDbContext>();
    await db.MigrateOneAtATimeAsync();
}

app.MapOpenApi();

app.UseMiddleware<GlobalExceptionHandlingMiddleware>();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = UIResponseWriter.WriteHealthCheckUIResponse
});

app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false
});

app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready")
});
```

- `/health/live` ไม่ตรวจ Dependency ใด ๆ (`Predicate = _ => false`) เพื่อยืนยันเพียงว่าโปรเซส Kestrel ยังตอบสนอง
- `/health/ready` ตรวจเฉพาะรายการที่ติดแท็ก `"ready"` (ปัจจุบันคือ PostgreSQL ผ่าน `AddNpgSql`)
- `/health` ตรวจทุกอย่างและส่ง JSON รายละเอียดผ่าน `UIResponseWriter.WriteHealthCheckUIResponse` โดยเส้นทาง `/health*` ไม่ถูก Proxy ออกภายนอกผ่าน Nginx เพื่อจำกัดไว้ในเครือข่าย Docker เท่านั้น

[nginx.conf.template · L33–44](../../../frontend/nginx.conf.template#L33-L44)

```nginx
    # A backend that does not answer is skipped quickly: before the DNS forgets it, because Nginx does not try another one
    # when only one is left in its list. What it may have started already is not sent a second time
    proxy_connect_timeout 300ms;
    proxy_next_upstream error timeout;
    proxy_http_version 1.1;
    proxy_set_header Host $http_host;
    proxy_set_header X-Forwarded-For $remote_addr;
    proxy_set_header X-Forwarded-Proto $scheme;
    proxy_set_header Connection "";

    error_page 429 @too_many_requests;
    error_page 502 504 @unavailable;
```

การตั้ง `proxy_connect_timeout` เพียง `300ms` (สั้นกว่า DNS TTL `5s` ของ Docker) ทำให้ Nginx สลับไปเครื่องที่ยังทำงานอยู่ได้ทันเวลา หาก Backend ล่มทั้งสองเครื่อง `@unavailable` จะส่งคืน `503 SERVICE_UNAVAILABLE` ในรูปแบบ JSON มาตรฐาน

## จะเกิดอะไรขึ้นเมื่อเกิดข้อผิดพลาด?

- **PostgreSQL ล่ม**: `/health` และ `/health/ready` ตอบ `503 Unhealthy` ส่วน `/health/live` ยังคงตอบ `200 Healthy` เพื่อไม่ให้ Orchestrator สั่งรีสตาร์ตคอนเทนเนอร์ API โดยเปล่าประโยชน์
- **API 1 ตัวหยุดทำงาน**: WebSocket ที่เชื่อมกับเครื่องนั้นจะหลุด `NotificationStore` จะต่อใหม่เข้าเครื่องที่เหลือและเรียก `load()` เก็บตกแจ้งเตือน ส่วน Kafka จะสลับ Partition ภายใน ~10 วินาที

## วิธีตรวจสอบ

ภายในระบบ Docker Compose ที่รันอยู่:

```bash
docker compose exec backend curl -s http://localhost:8080/health
```

ผลลัพธ์ที่คาดหวัง: รายงาน JSON แสดง `"status": "Healthy"` และ `"postgres": { "status": "Healthy" }`

หัวข้อที่เกี่ยวข้อง · [Nginx Reverse Proxy และการจำกัดอัตราคำขอ](nginx-proxy-and-rate-limiting.md) · [SignalR และ Redis Backplane](signalr-and-redis-backplane.md)

---

ก่อนหน้า · [Docker Compose และ Multi-Stage Builds](docker-compose-and-multi-stage-builds.md) · ถัดไป · [OpenTelemetry, Prometheus และ Jaeger](opentelemetry-prometheus-jaeger.md)
