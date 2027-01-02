# SignalR และ Redis Backplane (SignalR and Redis Backplane)

[README](../../../README.th.md#การทำงานหลาย-backend-พร้อมกัน) · [คู่มือฉบับเดินเรื่อง](../concepts.md#ขั้นตอนที่-5-อีเวนต์แบบอะซิงโครนัสและการแจ้งเตือนสด) · อีเวนต์และการแจ้งเตือนเรียลไทม์

## การแจ้งเตือนแบบเรียลไทม์ส่งไปถึงพนักงานที่เชื่อมต่ออยู่กับ API Replica อีกตัวหนึ่งได้อย่างไร?

เมื่อมี API 2 Replica อยู่หลัง Nginx เบราว์เซอร์ของสุดาอาจเปิด WebSocket อยู่กับ **Replica #1** ขณะที่ Kafka ส่งอีเวนต์อนุมัติใบลาไปให้ `LeaveEventConsumer` บน **Replica #2** เนื่องจาก SignalR แต่ละตัวรู้จักเฉพาะ TCP Socket ที่เชื่อมอยู่กับตนเอง Replica #2 จึงส่งตรงไปหาเบราว์เซอร์สุดาไม่ได้

ระบบแก้ปัญหานี้ด้วย 2 ส่วนที่ทำงานร่วมกัน:
1. **Redis SignalR Backplane**: เมื่อกำหนด `REDIS_CONNECTION` (เหมือนใน `docker-compose.yml`) `NotificationsModule` จะลงทะเบียน `AddStackExchangeRedis` บนแชนเนล `leave-management` ทำให้ Replica #2 ส่งข้อความไปยัง Redis Pub/Sub แล้ว Replica #1 รับช่วงส่ง `ReceiveNotification` ผ่าน WebSocket ของสุดาทันที
2. **WebSocket ตรงโดยไม่ Negotiate**: `NotificationStore` เชื่อมต่อด้วย `transport: HttpTransportType.WebSockets` และ `skipNegotiation: true` ตัดขั้นตอน Handshake หลายรอบออก จึงไม่ต้องตั้ง Sticky Session บน Nginx

```mermaid
sequenceDiagram
    participant K as Kafka
    participant R2 as API Replica #2
    participant Red as Redis 8 Pub/Sub
    participant R1 as API Replica #1
    participant B as เบราว์เซอร์สุดา (WS)

    K->>R2: LeaveEvent (Approved)
    R2->>R2: บันทึก Notification ลง PostgreSQL
    R2->>Red: ส่งเข้ากลุ่ม SignalR (userId ของสุดา)
    Red->>R1: กระจายข้อความข้ามอินสแตนซ์
    R1->>B: WebSocket push: ReceiveNotification
```

## การทำงานในโปรเจกต์นี้

[NotificationsModule.cs · L35–63](../../../backend/Modules/LeaveManagement.Notifications/NotificationsModule.cs#L35-L63)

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

ตัวเลือก Redis 2 ข้อถูกตั้งไว้เพื่อความทนทาน:
- `AbortOnConnectFail = false`: API ยังสตาร์ตได้แม้ Redis ยังเปิดไม่เสร็จหรือออฟไลน์
- `BacklogPolicy = BacklogPolicy.FailFast`: หาก Redis ล่ม `ShowAsync` จะจบอย่างรวดเร็วพร้อม Warning แทนที่จะทำให้ `LeaveEventConsumer` ค้าง และเนื่องจาก Redis ใช้แค่ส่งต่อข้อความชั่วคราว `docker-compose.yml` จึงปิดการเขียนลงดิสก์ (`--save "" --appendonly no`)

[NotificationHub.cs · L5–26](../../../backend/Modules/LeaveManagement.Notifications/NotificationHub.cs#L5-L26)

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

หากผู้ใช้เปิดหลายแท็บ ทุกการเชื่อมต่อจะเข้ากลุ่ม SignalR ตาม `userId` (`Context.UserIdentifier`) ทำให้ทุกแท็บได้รับแจ้งเตือนพร้อมกัน

## จะเกิดอะไรขึ้นเมื่อเกิดข้อผิดพลาด?

- **Redis ล่ม**: การยื่น/อนุมัติใบลาและการบันทึกแจ้งเตือนยังทำงานปกติ แค่ไม่มีการ Push สดชั่วคราว ผู้ใช้จะเห็นแจ้งเตือนผ่าน `GET /api/notifications` เมื่อเปิดหน้าหรือเชื่อมต่อใหม่
- **API Replica รีสตาร์ต**: `NotificationStore` เชื่อมต่อใหม่อัตโนมัติแบบเว้นระยะ (`0s`, `1s`, `3s`, `10s`, จากนั้น `30s`) และเรียก `this.load()` ใน `onreconnected` เพื่อเก็บตกข้อความที่พลาดไป
- **ไม่ได้ตั้ง `REDIS_CONNECTION`**: เมื่อรัน Backend เดี่ยวนอก Docker ระบบ SignalR ทำงานในหน่วยความจำได้ทันที

## วิธีตรวจสอบ

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~NotificationEndpointTests|FullyQualifiedName~EventDeliveryTests"
```

ผลลัพธ์ที่คาดหวัง: เทสต์ยืนยันการส่งข้อความผ่าน SignalR Hub ไปยังกลุ่มผู้ใช้ที่ยืนยันตัวตนแล้ว และ REST API ของการแจ้งเตือน (`GET /api/notifications`, `PATCH .../read`, `PATCH .../read-all`)

หัวข้อที่เกี่ยวข้อง · [การแจ้งเตือนแบบ Idempotent](idempotent-notifications.md) · [Angular Signals Stores](angular-signals-stores.md) · [Nginx Reverse Proxy และการจำกัดอัตราคำขอ](nginx-proxy-and-rate-limiting.md)

---

ก่อนหน้า · [การแจ้งเตือนแบบ Idempotent](idempotent-notifications.md) · ถัดไป · [Angular Signals Stores](angular-signals-stores.md)
