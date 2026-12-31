# Testcontainers และ Architecture Tests (Testcontainers and Architecture Tests)

[README](../../../README.th.md#การรันชุดทดสอบ) · [คู่มือฉบับเดินเรื่อง](../concepts.md#ขั้นตอนที่-7-การรับมือข้อผิดพลาด-observability-และการตรวจสอบ) · การสังเกตการณ์และการทดสอบ

## xUnit, Testcontainers (PostgreSQL + Kafka), Vitest และ `ModuleBoundaryTests` พิสูจน์การทำงานพร้อมกันและขอบเขตโมดูลได้อย่างไร?

EF Core In-Memory Provider และ SQLite ไม่รองรับ `SELECT ... FOR UPDATE`, คอลัมน์ `xmin`, Partial Unique Index, `CHECK` Constraint หรือ Advisory Lock ของ PostgreSQL การทดสอบ Concurrency บนฐานข้อมูลจำลองจะผ่านเสมอแม้ Row Lock จะพังทั้งหมด

โปรเจกต์ `LeaveManagement.API.Tests` จึงใช้ **Testcontainers** รัน **PostgreSQL 16** จริง (และ **Apache Kafka 3.9** จริงสำหรับ `EventDeliveryTests`) เพื่อให้รันเทสต์หลายคลาสขนานกันได้เร็ว `PostgresServer` จะ Migrate ฐานข้อมูลต้นแบบ `leave_template` เพียงครั้งเดียวต่อการรัน แล้วโคลนด้วย `CREATE DATABASE ... TEMPLATE leave_template` ให้แต่ละคลาสทดสอบ ส่วนฝั่ง Frontend ใช้ **Vitest + jsdom** ทดสอบ Signal Stores, Pipes, Date Helpers และ Components

```mermaid
flowchart TD
    Run["dotnet test LeaveManagement.slnx"] --> PG["PostgresServer (Singleton)\nสตาร์ต postgres:16-alpine 1 ตัว\nMigrate leave_template ครั้งเดียว"]
    PG --> Clone1["Class A: CREATE DATABASE test_... TEMPLATE leave_template"]
    PG --> Clone2["Class B: CREATE DATABASE test_... TEMPLATE leave_template"]
    Clone1 --> API1["LeaveApiFactory\n(Testing env, ปิด hosted services)"]
    Clone2 --> API2["EventDeliveryTests\n(+ Testcontainers Kafka 3.9 + Outbox/Consumer)"]
    FE["cd frontend && npm test"] --> Vitest["Vitest 4 + jsdom\n7 ไฟล์ทดสอบ"]
```

## การทำงานในโปรเจกต์นี้

[PostgresServer.cs · L18–39](../../../backend/LeaveManagement.API.Tests/Infrastructure/PostgresServer.cs#L18-L39)

```csharp
    private const string TemplateDatabase = "leave_template";

    private static readonly Lazy<Task<PostgreSqlContainer>> Container = new(StartAsync);
    private static readonly SemaphoreSlim Creating = new(1, 1);

    public static async Task<string> CreateDatabaseAsync(bool migrated = true)
    {
        var container = await Container.Value;
        var name = $"test_{Guid.NewGuid():N}";

        await Creating.WaitAsync();
        try
        {
            await ExecuteAsync(container.GetConnectionString(), $"CREATE DATABASE {name} TEMPLATE {(migrated ? TemplateDatabase : "template0")}");
        }
        finally
        {
            Creating.Release();
        }

        return ConnectionString(container, name);
    }
```

PostgreSQL สำหรับเทสต์รันด้วย `max_connections=300`, `fsync=off` และ `synchronous_commit=off` เพื่อความเร็ว ตัว `Creating` (`SemaphoreSlim(1, 1)`) จัดคิวเฉพาะตอนโคลน `TEMPLATE` (เพราะ PostgreSQL ไม่อนุญาตให้โคลนจาก Template เดียวกันพร้อมกัน) จากนั้นแต่ละคลาสทดสอบจะรันขนานกันบนฐานข้อมูลแยกของตนเอง

[LeaveApiFactory.cs · L17–35](../../../backend/LeaveManagement.API.Tests/Infrastructure/LeaveApiFactory.cs#L17-L35)

```csharp
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var database = new NpgsqlConnectionStringBuilder(ConnectionString);

        builder.UseEnvironment("Testing");
        builder.UseSetting("POSTGRES_HOST", database.Host);
        builder.UseSetting("POSTGRES_PORT", database.Port.ToString());
        builder.UseSetting("POSTGRES_DB", database.Database);
        builder.UseSetting("POSTGRES_USER", database.Username);
        builder.UseSetting("POSTGRES_PASSWORD", database.Password);
        builder.UseSetting("JWT_SECRET", "test-secret-key-minimum-32-characters-long");
        builder.UseSetting("JWT_ISSUER", "LeaveManagementAPI");
        builder.UseSetting("JWT_AUDIENCE", "LeaveManagementClient");
        builder.UseSetting("JWT_EXPIRY_MINUTES", "60");
        builder.UseSetting("REFRESH_TOKEN_EXPIRY_DAYS", "7");
        builder.UseSetting("KAFKA_BOOTSTRAP_SERVERS", KafkaBootstrapServers);

        builder.ConfigureServices(services => services.RemoveAll<IHostedService>());
    }
```

การถอด `IHostedService` ออกใน `LeaveApiFactory` ทำให้เทสต์ Endpoint ควบคุมผลได้แม่นยำ (อีเวนต์จะค้างอยู่ใน `messaging."OutboxEvents"` ให้ตรวจสอบได้) ขณะที่ `EventDeliveryTests` และ `LeaveRequestExpiryServiceTests` จะสั่งสตาร์ต `OutboxPublisher`, `LeaveEventConsumer` หรือเรียก `LeaveRequestExpiryService.ProcessExpiredRequestsAsync` โดยตรง

## จะเกิดอะไรขึ้นเมื่อเกิดข้อผิดพลาด?

- **ไม่ได้เปิด Docker**: ชุดทดสอบ Testcontainers ฝั่ง Backend จะสตาร์ตไม่ได้ ส่วนชุดทดสอบ Vitest ฝั่ง Frontend (`cd frontend && npm test`) ไม่ต้องใช้ Docker
- **ช่องว่างการทดสอบที่ทราบ**: ยังไม่มี E2E Browser Test (เช่น Playwright) และยังไม่มี CI/CD Workflow (`.github/workflows/`) ใน Repository นี้

## วิธีตรวจสอบ

รันทั้งชุดทดสอบและ Build ฝั่ง Frontend:

```bash
dotnet test LeaveManagement.slnx
cd frontend && npm test && npm run build
```

ผลลัพธ์ที่คาดหวัง: ชุดทดสอบ xUnit ฝั่ง Backend (API, Concurrency, Team Limit, Messaging, Migrations, OpenAPI และ Module Boundaries) และ Vitest ฝั่ง Frontend ผ่านทั้งหมด และ Angular Build สำเร็จที่ `frontend/dist/`

หัวข้อที่เกี่ยวข้อง · [ขอบเขตและสัญญาของโมดูล](module-contracts-and-boundaries.md) · [Pessimistic Locking และการป้องกัน Deadlock](pessimistic-locking-and-deadlocks.md)

---

ก่อนหน้า · [OpenTelemetry, Prometheus และ Jaeger](opentelemetry-prometheus-jaeger.md) · ถัดไป · [กลับสู่คู่มือฉบับเดินเรื่อง](../concepts.md)
