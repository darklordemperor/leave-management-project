# Health Checks and Failover

[README](../../README.md#health-check-endpoints) · [Guide](../concepts.md#step-7-failure-handling-observability-and-verification) · Infrastructure & Reverse Proxy

## How do `/health`, `/health/live`, `/health/ready`, and Nginx `proxy_next_upstream` handle replica outages?

When one of the two API replicas crashes or restarts, orchestrators need to distinguish between "the process is alive" and "the process can reach PostgreSQL", while Nginx needs to route around the failed replica quickly without accidentally re-sending a write request that the failed replica already started executing.

The API exposes three health endpoints (`/health`, `/health/live`, `/health/ready`) and Nginx configures a `300ms` connect timeout with `proxy_next_upstream error timeout` (note: non-idempotent POST/PATCH methods are not retried after the request has been sent to an upstream).

```mermaid
flowchart TD
    Req["Incoming Request"] --> Nginx["Nginx upstream backend\nconnect_timeout=300ms\nmax_fails=1 fail_timeout=5s"]
    Nginx -->|Try Replica #1| R1{"Replica #1\nreachable?"}
    R1 -->|TCP error / 300ms timeout| R2["Fail over to Replica #2"]
    R1 -->|Connected & started| Resp["Return response\n(no duplicate replay)"]
    R2 --> Resp
    Docker["Docker Healthcheck"] --> H["GET /health\nApp + NpgSql check"]
```

## How the project implements it

[Program.cs · L35–70](../../backend/LeaveManagement.API/Program.cs#L35-L70)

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

- `/health/live` runs zero dependency checks (`Predicate = _ => false`), proving only that the Kestrel HTTP process responds.
- `/health/ready` executes checks tagged `"ready"` (currently PostgreSQL via `AddNpgSql`).
- `/health` runs all checks and formats detailed JSON via `UIResponseWriter.WriteHealthCheckUIResponse`. Notice `/health*` is intentionally **not** proxied by Nginx, so it stays internal to the Docker network.

[nginx.conf.template · L33–44](../../frontend/nginx.conf.template#L33-L44)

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

Keeping `proxy_connect_timeout` at `300ms` (well shorter than Docker DNS's `5s` TTL) ensures Nginx fails over to the healthy replica while both IPs are still in its upstream pool. If both replicas are down, `@unavailable` returns `503 SERVICE_UNAVAILABLE` in the standard JSON envelope.

## What happens when it fails?

- **PostgreSQL down**: `/health` and `/health/ready` return `503 Unhealthy`; `/health/live` still returns `200 Healthy` so orchestrators do not needlessly restart healthy API containers during a database outage.
- **One API replica stops**: In-flight WebSocket connections on that replica drop; `NotificationStore` reconnects to the surviving replica and calls `load()` to recover missed notifications. Kafka rebalances its consumer group within ~10 seconds.

## What to check

Inside a running Docker Compose stack:

```bash
docker compose exec backend curl -s http://localhost:8080/health
```

Expected result: JSON health report showing `"status": "Healthy"` and `"postgres": { "status": "Healthy" }`.

Related · [Nginx Proxy and Rate Limiting](nginx-proxy-and-rate-limiting.md) · [SignalR and Redis Backplane](signalr-and-redis-backplane.md)

---

Previous · [Docker Compose and Multi-Stage Builds](docker-compose-and-multi-stage-builds.md) · Next · [OpenTelemetry, Prometheus, and Jaeger](opentelemetry-prometheus-jaeger.md)
