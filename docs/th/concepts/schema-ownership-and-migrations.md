# ความเป็นเจ้าของ Schema และ Migrations (Schema Ownership and Migrations)

[README](../../../README.th.md#สถาปัตยกรรมระบบ) · [คู่มือฉบับเดินเรื่อง](../concepts.md#ภาพรวมสถาปัตยกรรม) · ฐานข้อมูลและประสิทธิภาพ

## PostgreSQL ทั้ง 4 Schema ใช้ประวัติ EF Core Migration ร่วมกันและรัน Migration อย่างปลอดภัยบนหลาย Replica ได้อย่างไร?

เมื่อ Docker Compose สตาร์ต API 2 Replica พร้อมกันบนฐานข้อมูลเปล่า ทั้งคู่จะเรียก `MigrateAsync()` พร้อมกัน แม้ EF Core จะมีตารางล็อก Migration ภายในฐานข้อมูลเป้าหมาย แต่การแข่งกันสร้างฐานข้อมูลตั้งแต่ต้นก็ยังชนกันได้ ขณะเดียวกันแต่ละโมดูลต้องการแยกตารางของตนไว้ใน Schema ของตัวเอง (`identity`, `leave`, `notifications`, `messaging`)

โปรเจกต์ Host รวมทุก `IModuleModel` ไว้ใน `LeaveManagementDbContext` (เก็บประวัติ Migration ชุดเดียวใน `public."__EFMigrationsHistory"`) บังคับ `SearchPath = "public"` และจัดคิวการรัน Migration ด้วย PostgreSQL Session Advisory Lock (`pg_advisory_lock(7201002)`) บนฐานข้อมูลระบบ `postgres` ที่มีอยู่เสมอ

```mermaid
flowchart TD
    R1["API Replica #1 เริ่มทำงาน"] --> Lock["pg_advisory_lock(7201002)\nบนฐานข้อมูล 'postgres'"]
    R2["API Replica #2 เริ่มทำงาน"] --> Lock
    Lock -->|Replica #1 ได้ล็อกก่อน| Mig["EF Core MigrateAsync()\nรัน Migration ทั้ง 9 ไฟล์ across\nidentity, leave, notifications, messaging"]
    Mig --> Rel["ปิดการเชื่อมต่อ -> ปล่อยล็อก"]
    Rel --> R2Go["Replica #2 ได้ล็อกต่อ\nเห็นว่าไม่เหลือ Migration ค้าง จึงเปิดรับคำขอ"]
```

## การทำงานในโปรเจกต์นี้

[DatabaseExtensions.cs · L8–46](../../../backend/LeaveManagement.API/Data/DatabaseExtensions.cs#L8-L46)

```csharp
    private const long MigrationLock = 7_201_002;

    public static DbContextOptionsBuilder UseLeaveDatabase(this DbContextOptionsBuilder options, string connectionString)
    {
        var settings = new NpgsqlConnectionStringBuilder(connectionString)
        {
            // Otherwise PostgreSQL first looks in the schema with the name of the user. A user "leave" would not find the
            // history of the migrations there and create everything again
            SearchPath = "public"
        };
        // Deadlocks count as transient failures, so the transaction that PostgreSQL ended runs again
        return options.UseNpgsql(
            settings.ConnectionString, npgsql => npgsql.EnableRetryOnFailure(3, TimeSpan.FromSeconds(1), null));
    }

    /// <summary>
    /// For instances that start together: one creates the tables, the others wait for it. The lock of EF Core alone
    /// does not hold them back from a new database.
    /// </summary>
    public static async Task MigrateOneAtATimeAsync(
        this LeaveManagementDbContext db,
        CancellationToken cancellationToken = default)
    {
        // In the database that always exists, because ours may not yet. Closing the connection releases the lock
        var connectionString = new NpgsqlConnectionStringBuilder(db.Database.GetConnectionString())
        {
            Database = "postgres",
            Pooling = false
        };
        await using var connection = new NpgsqlConnection(connectionString.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand($"SELECT pg_advisory_lock({MigrationLock})", connection)
        {
            CommandTimeout = 0
        };
        await command.ExecuteNonQueryAsync(cancellationToken);

        await db.Database.MigrateAsync(cancellationToken);
    }
```

การกำหนด `Pooling = false` บน Connection ที่ถือล็อกทำให้เมื่อ `Dispose` แล้ว PostgreSQL ปิดเซสชันจริงและปล่อย Advisory Lock ทันที แทนที่จะคืนเซสชันที่ยังถือล็อกอยู่กลับเข้า Pool

[Program.cs · L44–49](../../../backend/LeaveManagement.API/Program.cs#L44-L49)

```csharp
if (app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Docker"))
{
    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<LeaveManagementDbContext>();
    await db.MigrateOneAtATimeAsync();
}
```

Migration อัตโนมัติตอนเปิดโปรแกรมจะทำงาน **เฉพาะ** ในสภาพแวดล้อม `Development` และ `Docker` เท่านั้น สำหรับ Production ต้องรัน Migration แยกต่างหากอย่างตั้งใจ (เช่น `dotnet ef database update` หรือสคริปต์ SQL)

## จะเกิดอะไรขึ้นเมื่อเกิดข้อผิดพลาด?

- **โมเดลไม่ตรงกับ Migration**: หากแก้ Entity โดยลืมสร้าง Migration ใหม่ เทสต์ `ModuleBoundaryTests.The_migrations_are_up_to_date_with_the_modules` จะไม่ผ่านทันที (`db.Database.HasPendingModelChanges()`)
- **เพดาน Connection Pool**: แต่ละ Replica ตั้ง `Maximum Pool Size` ตาม `POSTGRES_MAX_POOL_SIZE` (ค่าเริ่มต้น `40`) เมื่อมี 2 Replica รวมสูงสุดคือ `80` ต่ำกว่าค่า `max_connections = 100` ของ PostgreSQL หากเพิ่ม `BACKEND_REPLICAS` ต้องลด `POSTGRES_MAX_POOL_SIZE` หรือเพิ่ม `max_connections`

## วิธีตรวจสอบ

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~MigrationTests|FullyQualifiedName~The_migrations_are_up_to_date"
```

ผลลัพธ์ที่คาดหวัง: ยืนยันว่าทั้ง 9 Migration รันบน PostgreSQL ใหม่ได้ครบและตรงกับ Model Snapshot ปัจจุบัน

หัวข้อที่เกี่ยวข้อง · [Modular Monolith](modular-monolith.md) · [ดัชนีและแผนการคิวรี](indexes-and-query-plans.md)

---

ก่อนหน้า · [งานพื้นหลังหมดอายุใบลา](background-expiry-job.md) · ถัดไป · [การแบ่งหน้าด้วย Cursor Pagination](cursor-pagination.md)
