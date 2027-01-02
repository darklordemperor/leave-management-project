# SignalR and Redis Backplane

[README](../../README.md#several-backends) · [Guide](../concepts.md#step-5-asynchronous-events-and-live-notifications) · Events & Realtime Notifications

## How does a live notification reach an employee connected to a different API replica?

With two API replicas behind Nginx, Suda's browser WebSocket might be connected to **Replica #1**, while Kafka delivers her approval event to `LeaveEventConsumer` running on **Replica #2**. Because each SignalR server only holds TCP sockets for its own connected browsers, Replica #2 cannot push directly to Suda's socket.

The system solves this with two coordinated pieces:
1. **Redis SignalR Backplane**: When `REDIS_CONNECTION` is configured (as in `docker-compose.yml`), `NotificationsModule` registers `AddStackExchangeRedis` on channel prefix `leave-management`. Replica #2 publishes the group broadcast (`userId`) to Redis Pub/Sub; Replica #1 receives it and pushes `ReceiveNotification` over Suda's open WebSocket.
2. **Direct WebSockets without negotiation**: `NotificationStore` connects with `transport: HttpTransportType.WebSockets` and `skipNegotiation: true`, eliminating the multi-request negotiate handshake that would otherwise require sticky sessions on Nginx.

```mermaid
sequenceDiagram
    participant K as Kafka
    participant R2 as API Replica #2
    participant Red as Redis 8 Pub/Sub
    participant R1 as API Replica #1
    participant B as Suda's Browser (WS)

    K->>R2: LeaveEvent (Approved)
    R2->>R2: Save Notification in PostgreSQL
    R2->>Red: Publish to SignalR group (Suda's userId)
    Red->>R1: Broadcast message
    R1->>B: WebSocket push: ReceiveNotification
```

## How the project implements it

[NotificationsModule.cs · L35–63](../../backend/Modules/LeaveManagement.Notifications/NotificationsModule.cs#L35-L63)

```csharp
        var signalR = services.AddSignalR();
        if (configuration["REDIS_CONNECTION"] is { Length: > 0 } redis)
        {
            // Every instance only knows its own browsers, so they pass notifications on to each other
            signalR.AddStackExchangeRedis(redis, options =>
            {
                options.Configuration.ChannelPrefix = RedisChannel.Literal("leave-management");
                options.Configuration.AbortOnConnectFail = false;
                // While Redis is away nobody waits for it: the notification is in the database
                options.Configuration.BacklogPolicy = BacklogPolicy.FailFast;
            });
        }

        // Browsers cannot send a header when they open a WebSocket, so the hub also takes the token from the query
        services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
            options.Events = new JwtBearerEvents
            {
                OnMessageReceived = context =>
                {
                    var accessToken = context.Request.Query["access_token"];

                    if (!string.IsNullOrEmpty(accessToken) && context.HttpContext.Request.Path.StartsWithSegments(HubPath))
                    {
                        context.Token = accessToken;
                    }

                    return Task.CompletedTask;
                }
            });
```

Two Redis options are deliberately chosen for resilience:
- `AbortOnConnectFail = false`: The API still boots even if Redis is starting up or offline.
- `BacklogPolicy = BacklogPolicy.FailFast`: When Redis is unreachable, `ShowAsync` fails fast and logs a warning instead of stalling `LeaveEventConsumer`. Because Redis only relays ephemeral live pushes, `docker-compose.yml` disables disk persistence (`--save "" --appendonly no`).

[NotificationHub.cs · L5–26](../../backend/Modules/LeaveManagement.Notifications/NotificationHub.cs#L5-L26)

```csharp
internal sealed class NotificationHub : Hub
{
    public override async Task OnConnectedAsync()
    {
        if (Context.UserIdentifier is { } userId)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, userId);
        }

        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (Context.UserIdentifier is { } userId)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, userId);
        }

        await base.OnDisconnectedAsync(exception);
    }
}
```

When a user opens multiple tabs, each connection joins the SignalR group named after their `userId` (`Context.UserIdentifier`), so all open tabs receive the notification simultaneously.

## What happens when it fails?

- **Redis down**: Leave operations and notification storage continue working normally. Live push is skipped until Redis recovers; users see saved notifications via `GET /api/notifications` when they load or reconnect.
- **API replica restarts**: `NotificationStore` automatically reconnects with backoff (`0s`, `1s`, `3s`, `10s`, then `30s`) and calls `this.load()` in `onreconnected` to catch up on any notifications missed during the disconnect.
- **No `REDIS_CONNECTION` set**: When running a single local backend outside Docker, SignalR works standalone in memory.

## What to check

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~NotificationEndpointTests|FullyQualifiedName~EventDeliveryTests"
```

Expected result: Tests confirm SignalR hub delivery to authenticated user groups and notification REST endpoints (`GET /api/notifications`, `PATCH .../read`, `PATCH .../read-all`).

Related · [Idempotent Notifications](idempotent-notifications.md) · [Angular Signals Stores](angular-signals-stores.md) · [Nginx Proxy and Rate Limiting](nginx-proxy-and-rate-limiting.md)

---

Previous · [Idempotent Notifications](idempotent-notifications.md) · Next · [Angular Signals Stores](angular-signals-stores.md)
