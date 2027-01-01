# งานพื้นหลังหมดอายุใบลา (Background Expiry Job)

[README](../../../README.th.md#งานพื้นหลัง-background-services) · [คู่มือฉบับเดินเรื่อง](../concepts.md#ขั้นตอนที่-6-การหมดอายุอัตโนมัติและการตรวจสอบของ-hr) · โดเมนใบลาและการทำงานพร้อมกัน

## `LeaveRequestExpiryService` ทำให้ใบลาค้างเก่าหมดอายุบนหลาย Replica โดยไม่คืนวันลาซ้ำสองครั้งได้อย่างไร?

หากผู้จัดการลืมพิจารณาใบลาที่ค้างอยู่เป็นเดือน วันลาของสุดาจะถูกกันค้างไว้ตลอดไป ระบบจึงต้องมีงานพื้นหลังช่วยปรับใบลาที่เลยกำหนดเป็น `Expired` คืนวันลา และแจ้งเตือนเธอ แต่เนื่องจาก Docker Compose รัน **API 2 Replica** พร้อมกัน งานหมดอายุทั้งสองตัวอาจตื่นขึ้นวินาทีเดียวกัน หรือสุดาอาจกด **Cancel** ในจังหวะเดียวกันพอดี

`LeaveRequestExpiryService` ทำงานทุก **1 ชั่วโมง** ด้วย `PeriodicTimer` โดยประมวลผลเป็นชุดละไม่เกิน **100 พนักงาน** ต่อ Transaction ล็อก `EmployeeProfiles` เรียงตาม `UserId` จากนั้นคิวรีและล็อกเฉพาะ `LeaveRequests` ที่ยัง `Pending` และเลย `ExpiresAt` (`ORDER BY "EmployeeId", "Id" FOR UPDATE`) หากอีก Replica หรือผู้ใช้เปลี่ยนสถานะใบลาไปแล้วระหว่างรอล็อก เงื่อนไข `WHERE "Status" = 0` จะข้ามแถวนั้นโดยอัตโนมัติ

```mermaid
flowchart TD
    Timer["PeriodicTimer (ทุก 1 ชั่วโมง)"] --> Find["หา EmployeeId สูงสุด 100 คน\nที่มีใบลา Pending และ ExpiresAt <= UtcNow"]
    Find -->|ไม่พบ| Done["พักรอชั่วโมงถัดไป"]
    Find -->|พบชุด <= 100| Tx["TransactionRunner.RunAsync"]
    Tx --> L1["ล็อก EmployeeProfiles\nORDER BY UserId FOR UPDATE"]
    L1 --> L2["ล็อก LeaveRequests ที่ยัง Pending\nและ ExpiresAt <= now FOR UPDATE"]
    L2 --> Mutate["ตั้ง Status=Expired, GiveLeaveBack,\nOutbox.Add(Expired)"]
    Mutate --> Commit["Commit + บันทึก leave.operations"]
    Commit --> Find
```

## การทำงานในโปรเจกต์นี้

[LeaveRequestExpiryService.cs · L28–62](../../../backend/Modules/LeaveManagement.Leave/LeaveRequestExpiryService.cs#L28-L62)

```csharp
    public async Task ProcessExpiredRequestsAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var repository = scope.ServiceProvider.GetRequiredService<ILeaveRequestRepository>();
            var outbox = scope.ServiceProvider.GetRequiredService<IOutbox>();
            var transactions = scope.ServiceProvider.GetRequiredService<ITransactionRunner>();
            var now = DateTime.UtcNow;

            while (true)
            {
                var employeeIds = await repository.ListEmployeesWithExpiredPendingAsync(now, BatchSize, cancellationToken);
                if (employeeIds.Count == 0)
                {
                    return;
                }

                var expired = await transactions.RunAsync(
                    token => ExpireAsync(repository, outbox, employeeIds, now, token), cancellationToken);

                metrics.Operation("expire", LeaveOperationStatus.Success, expired);
                logger.LogInformation("Expired {Count} stale leave requests.", expired);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            metrics.ExpiryFailed();
            logger.LogError(ex, "Failed to process expired leave requests.");
        }
    }
```

เนื่องจาก `BackgroundService` เป็น Singleton จึงสร้าง Scoped Dependencies (`ILeaveRequestRepository`, `IOutbox`, `ITransactionRunner`) ผ่าน `IServiceScopeFactory.CreateAsyncScope()` การแบ่งชุดละ 100 พนักงานช่วยคุมเวลาถือล็อกให้สั้น ไม่กระทบคำขอ HTTP ของผู้ใช้จริง

[LeaveRequestExpiryService.cs · L65–90](../../../backend/Modules/LeaveManagement.Leave/LeaveRequestExpiryService.cs#L65-L90)

```csharp
    private static async Task<int> ExpireAsync(
        ILeaveRequestRepository repository,
        IOutbox outbox,
        IReadOnlyCollection<Guid> employeeIds,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var profiles = await repository.LockEmployeeProfilesAsync(employeeIds, cancellationToken);
        var expiredRequests = await repository.LockExpiredPendingAsync(employeeIds, now, cancellationToken);

        foreach (var request in expiredRequests)
        {
            request.Status = LeaveRequestStatus.Expired;
            request.UpdatedAt = now;

            if (profiles.TryGetValue(request.EmployeeId, out var profile))
            {
                profile.GiveLeaveBack(request.LeaveType, request.Days);
            }

            outbox.Add(LeaveEvent.From(request, LeaveEventType.Expired, now));
        }

        await repository.SaveChangesAsync(cancellationToken);
        return expiredRequests.Count;
    }
```

วันหมดอายุ (`ExpiresAt`) ถูกประทับลงใบลาตั้งแต่ตอนสร้างตามค่า `LEAVE_REQUEST_EXPIRE_DAYS` (ค่าเริ่มต้น `30` วัน) ดังนั้นการเปลี่ยนตัวแปรสภาพแวดล้อมภายหลังจะมีผลเฉพาะใบลาใหม่ และ `LeaveEvent.ExpiryDays` จะรายงานระยะเวลาที่แท้จริงของใบลานั้น

## จะเกิดอะไรขึ้นเมื่อเกิดข้อผิดพลาด?

- **ฐานข้อมูลหรือข้อผิดพลาดชั่วคราว**: ถูกดักจับใน `ProcessExpiredRequestsAsync` บันทึก Log และเพิ่มตัวนับ `metrics.ExpiryFailed()` (`leave_expiry_failures_total`) ซึ่ง Prometheus Alert `ExpiryJobFailing` จะแจ้งเตือนหากค่าเพิ่มขึ้นในรอบ 2 ชั่วโมง และงานจะลองใหม่อัตโนมัติในชั่วโมงถัดไป
- **2 Replica รันชนกัน หรือชนกับการกด Cancel**: เพราะล็อก `EmployeeProfiles` แล้วตามด้วย `LeaveRequests` เรียงตาม ID และเช็ก `Status = Pending` ซ้ำ วันลาจะถูกคืนไม่เกิน 1 ครั้ง และมี Event `Expired` ลง Outbox เพียง 1 รายการ
- **งานรายชั่วโมงอื่น**: `LeaveMaintenanceService` ใช้รูปแบบเดียวกันกับวันทำงานวันสุดท้าย วันลายกยอดที่หมดอายุ และไฟล์แนบเก่า ความผิดพลาดนับใน `leave_maintenance_failures_total` และมี Alert `MaintenanceJobFailing`

## วิธีตรวจสอบ

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~LeaveRequestExpiryServiceTests|FullyQualifiedName~Two_expiry_jobs_at_the_same_time|FullyQualifiedName~Expiry_job_and_cancel_at_the_same_time"
```

ผลลัพธ์ที่คาดหวัง: เทสต์ยืนยันการคืนวันลาเพียงครั้งเดียว การสร้าง Event `Expired` และความปลอดภัยเมื่อรันพร้อมกัน 2 ตัวหรือชนกับการยกเลิก

หัวข้อที่เกี่ยวข้อง · [Pessimistic Locking และการป้องกัน Deadlock](pessimistic-locking-and-deadlocks.md) · [Transactional Outbox](transactional-outbox.md)

---

ก่อนหน้า · [Idempotency และการป้องกันวันลาซ้อนทับ](idempotency-and-overlap-protection.md) · ถัดไป · [ความเป็นเจ้าของ Schema และ Migrations](schema-ownership-and-migrations.md)
