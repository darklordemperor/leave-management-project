# Pessimistic Locking และการป้องกัน Deadlock (Pessimistic Locking and Deadlocks)

[README](../../../README.th.md#การจัดการการทำงานพร้อมกัน-concurrency) · [คู่มือฉบับเดินเรื่อง](../concepts.md#ขั้นตอนที่-3-โควตาการลาของทีมและการทำงานพร้อมกัน) · โดเมนใบลาและการทำงานพร้อมกัน

## Row Locks, ลำดับการล็อกแบบเข้มงวด และการ Retry อัตโนมัติช่วยป้องกันการใช้วันลาซ้ำได้อย่างไร?

สมมติสุดาเหลือวันลาพักร้อน 5 วัน แล้วเปิดหลายแท็บ (หรือส่งคำขอพร้อมกัน 20 รายการ) เพื่อลาคนละวัน หากไม่มีการล็อก คำขอทั้ง 20 รายการอาจอ่านเจอ `AnnualLeaveBalance == 5` พร้อมกันภายใต้ระดับ Isolation `READ COMMITTED` ของ PostgreSQL แล้วหักวันลาเกินสิทธิ์ หรือกรณีผู้จัดการกดอนุมัติในเสี้ยววินาทีเดียวกับที่สุดากดยกเลิก อาจเกิดการคืนวันลาพร้อมกับการอนุมัติได้

Backend ป้องกัน Race Condition เหล่านี้ด้วย **Pessimistic Row Locks (`SELECT ... FOR UPDATE`)** ที่ต้องล็อกตาม **ลำดับเดียวกันทั้งระบบ** ภายใน `ITransactionRunner.RunAsync`:
1. `leave."EmployeeProfiles"` (เรียงตาม `"UserId"` เมื่อล็อกหลายคน)
2. `leave."ManagerProfiles"` (เฉพาะเมื่อต้องตรวจหรือเปลี่ยนโควตาทีม)
3. `leave."LeaveRequests"` (เรียงตาม `"EmployeeId", "Id"` ในงานหมดอายุแบบชุด)

```mermaid
flowchart LR
    Tx["ITransactionRunner.RunAsync\n(ล้าง ChangeTracker + BeginTransaction)"] --> L1["1. ล็อก EmployeeProfiles\nORDER BY UserId FOR UPDATE"]
    L1 --> L2["2. ล็อก ManagerProfile\nFOR UPDATE (หากมีโควตาทีม)"]
    L2 --> L3["3. ล็อก LeaveRequests\nFOR UPDATE"]
    L3 --> Check["ตรวจเงื่อนไขและแก้ไขข้อมูล"]
    Check --> Commit["Commit + ปลุก OutboxSignal"]
    L3 -. "40P01 เกิด Deadlock" .-> Retry["EF Core Execution Strategy\nลองใหม่สูงสุด 3 ครั้ง + SharedMetrics"]
    Retry -.-> Tx
```

## การทำงานในโปรเจกต์นี้

[LeaveRequestRepository.cs · L18–34](../../../backend/Modules/LeaveManagement.Leave/LeaveRequestRepository.cs#L18-L34)

```csharp
    public async Task<IDictionary<Guid, EmployeeProfile>> LockEmployeeProfilesAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken)
    {
        var ids = userIds.ToArray();
        return await dbContext.EmployeeProfiles
            .FromSql($"""SELECT * FROM leave."EmployeeProfiles" WHERE "UserId" = ANY({ids}) ORDER BY "UserId" FOR UPDATE""")
            .ToDictionaryAsync(profile => profile.UserId, cancellationToken);
    }

    public async Task<LeaveRequest?> LockLeaveRequestAsync(Guid id, CancellationToken cancellationToken)
    {
        var requests = await dbContext.LeaveRequests
            .FromSql($"""SELECT *, xmin FROM leave."LeaveRequests" WHERE "Id" = {id} FOR UPDATE""")
            .ToListAsync(cancellationToken);
        return requests.SingleOrDefault();
    }
```

ทุกเส้นทางที่มีการเขียนข้อมูล (`CreateAsync`, `UpdateAsync`, `CancelAsync`, `DecideAsync`, `LeaveRequestExpiryService`) ล็อก `EmployeeProfiles` ก่อนและ `LeaveRequests` เป็นลำดับสุดท้าย สังเกต `SELECT *, xmin` ใน `LockLeaveRequestAsync` เพื่อให้ EF Core อ่านคอลัมน์ระบบ `xmin` ของ PostgreSQL มาใส่ใน `LeaveRequest.Version` ด้วย

[TransactionRunner.cs · L12–38](../../../backend/Modules/LeaveManagement.Shared/Data/TransactionRunner.cs#L12-L38)

```csharp
    public Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        var firstAttempt = true;

        return dbContext.Database.CreateExecutionStrategy().ExecuteAsync(async token =>
        {
            if (!firstAttempt)
            {
                metrics.TransactionRetried();
            }

            firstAttempt = false;

            // Entities of a failed attempt, or read before the locks, would hide the current rows
            dbContext.ChangeTracker.Clear();
            await using var transaction = await dbContext.Database.BeginTransactionAsync(token);
            var result = await work(token);
            await transaction.CommitAsync(token);

            if (dbContext.ChangeTracker.Entries<OutboxEvent>().Any())
            {
                outboxSignal.EventsSaved();
            }

            return result;
        }, cancellationToken);
    }
```

`DatabaseExtensions.UseLeaveDatabase` ตั้งค่า `EnableRetryOnFailure(3, TimeSpan.FromSeconds(1), null)` เนื่องจาก Npgsql จัดให้ Deadlock (`40P01`) เป็น Transient Failure `TransactionRunner` จึงล้าง `ChangeTracker` ของ EF Core (ป้องกัน Entity เก่าที่แคชไว้มาบังข้อมูลล่าสุดหลังล็อก), เพิ่มตัวนับ `leave.transaction.retries` และรันงานซ้ำใหม่ เนื่องจากงานใน `RunAsync` อาจรันซ้ำได้ เซอร์วิสจึงห้ามส่งข้อความ Kafka หรือ SignalR จากข้างในโดยเด็ดขาด ให้เขียนลงฐานข้อมูลและ `IOutbox.Add` เท่านั้น

## จะเกิดอะไรขึ้นเมื่อเกิดข้อผิดพลาด?

- **เกิด Deadlock**: PostgreSQL ยุติ Transaction ฝั่งหนึ่ง `TransactionRunner` รันซ้ำอัตโนมัติสูงสุด 3 ครั้งและนับใน `leave.transaction.retries` ขณะเดียวกัน PostgreSQL จะบันทึก Log การรอล็อกเกิน 1 วินาที (`log_lock_waits=on`) และ Alert `Deadlocks` ใน Prometheus จะแจ้งเตือนหาก `pg_stat_database_deadlocks` เพิ่มขึ้น
- **ลองครบ 3 ครั้งแล้วยังล้มเหลว**: Exception จะถูกส่งขึ้นไปที่ `GlobalExceptionHandlingMiddleware` ตอบกลับ `500 UNHANDLED_EXCEPTION` โดยไม่มีการเปลี่ยนแปลงใดค้างในฐานข้อมูล

## วิธีตรวจสอบ

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~LeaveRequestConcurrencyTests"
```

ผลลัพธ์ที่คาดหวัง: เทสต์ Concurrency ทั้ง 10 กรณีผ่านบน PostgreSQL 16 จริง (รวมถึงคำขอพร้อมกัน 20 รายการต่อวันลา 5 วัน, อนุมัติชนกับยกเลิก และการจำลอง Deadlock ล็อกสลับลำดับเพื่อตรวจ Retry)

หัวข้อที่เกี่ยวข้อง · [Optimistic Concurrency ด้วย xmin](optimistic-concurrency-xmin.md) · [โควตาการลาพร้อมกันของทีม](team-leave-limit.md)

---

ก่อนหน้า · [โควตาการลาพร้อมกันของทีม](team-leave-limit.md) · ถัดไป · [Optimistic Concurrency ด้วย xmin](optimistic-concurrency-xmin.md)
