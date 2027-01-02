# การแจ้งเตือนแบบ Idempotent (Idempotent Notifications)

[README](../../../README.th.md#ระบบอีเวนต์-events) · [คู่มือฉบับเดินเรื่อง](../concepts.md#ขั้นตอนที่-5-อีเวนต์แบบอะซิงโครนัสและการแจ้งเตือนสด) · อีเวนต์และการแจ้งเตือนเรียลไทม์

## อะไรที่ป้องกันไม่ให้อีเวนต์ที่ Kafka ส่งซ้ำสร้างการแจ้งเตือนเบิ้ลให้พนักงาน?

เนื่องจาก `OutboxPublisher` และ Kafka รับประกันการส่งแบบ **At-least-once** อีเวนต์ `Approved` เดียวกันอาจถูกส่งมาสองครั้ง เช่น กรณี Replica ดับหลังส่งเข้า Kafka หรือช่วง Rebalance ของ Consumer Group หรือเมื่อผู้ดูแลสั่ง Replay แถวใน Outbox หากไม่มีการกันซ้ำ สุดาจะได้รับแจ้งเตือน "ใบลาได้รับการอนุมัติ" ซ้ำสองรายการและเลขแจ้งเตือนที่ยังไม่อ่านจะบวกเกินจริง

โมดูล `Notifications` ทำให้การจัดการเป็น **Idempotent** โดยใช้ `LeaveEvent.Id` (UUIDv7 ที่สร้างตอนเกิดอีเวนต์) เป็น Primary Key `"Id"` ของตาราง `notifications."Notifications"` แล้วบันทึกด้วยคำสั่ง `ON CONFLICT ("Id") DO NOTHING` ของ PostgreSQL และจะส่ง SignalR Push **เฉพาะเมื่อ** การ Insert เพิ่มแถวใหม่จริง (`rowsAffected > 0`) เท่านั้น

```mermaid
sequenceDiagram
    participant K as Kafka (leave-events)
    participant NS as NotificationService
    participant DB as notifications."Notifications"
    participant Hub as SignalR Hub

    K->>NS: ส่ง LeaveEvent (Id = E1, Approved)
    NS->>DB: INSERT ... ("Id" = E1) ON CONFLICT ("Id") DO NOTHING
    DB-->>NS: เพิ่มได้ 1 แถว
    NS->>Hub: ส่ง ReceiveNotification ไปยังกลุ่มของผู้ใช้

    K->>NS: ส่งซ้ำ LeaveEvent (Id = E1, Approved)
    NS->>DB: INSERT ... ("Id" = E1) ON CONFLICT ("Id") DO NOTHING
    DB-->>NS: เพิ่มได้ 0 แถว (ข้ามเพราะซ้ำ)
    Note over NS,Hub: ข้ามการส่ง SignalR — ไม่มีแถวหรือแจ้งเตือนซ้ำ
```

## การทำงานในโปรเจกต์นี้

[NotificationService.cs · L23–40](../../../backend/Modules/LeaveManagement.Notifications/NotificationService.cs#L23-L40)

```csharp
    public async Task NotifyAsync(LeaveEvent leaveEvent, CancellationToken cancellationToken)
    {
        if (Describe(leaveEvent) is not var (type, message))
        {
            return;
        }

        var notification = new Notification
        {
            Id = leaveEvent.Id,
            UserId = leaveEvent.EmployeeId,
            Message = message,
            Type = type,
            IsRead = false,
            CreatedAt = leaveEvent.OccurredAt,
            LeaveRequestId = leaveEvent.LeaveRequestId
        };

        if (await repository.AddOnceAsync(notification, cancellationToken))
        {
            await ShowAsync(notification, cancellationToken);
        }
    }
```

เมธอด `Describe` กรองการกระทำที่พนักงานทำเอง (`Requested`, `Updated`, `Cancelled`) ออกด้วยการคืน `null` แล้วแปลงเฉพาะ `Approved`, `Rejected` และ `Expired` เป็นการแจ้งเตือน

[NotificationRepository.cs · L37–45](../../../backend/Modules/LeaveManagement.Notifications/NotificationRepository.cs#L37-L45)

```csharp
    public async Task<bool> AddOnceAsync(Notification notification, CancellationToken cancellationToken)
    {
        return await dbContext.Database.ExecuteSqlAsync($"""
            INSERT INTO notifications."Notifications" ("Id", "UserId", "Message", "Type", "IsRead", "CreatedAt", "LeaveRequestId")
            VALUES ({notification.Id}, {notification.UserId}, {notification.Message}, {(int)notification.Type},
                    {notification.IsRead}, {notification.CreatedAt}, {notification.LeaveRequestId})
            ON CONFLICT ("Id") DO NOTHING
            """, cancellationToken) > 0;
    }
```

การใช้ `ExecuteSqlAsync` แบบใส่พารามิเตอร์ร่วมกับ `ON CONFLICT ("Id") DO NOTHING` จัดการการชนกันของข้อมูลซ้ำแบบ Atomic ใน PostgreSQL โดยไม่โยน Exception Primary Key ซ้ำ และไม่ต้องคิวรีเช็กก่อนเขียน

## จะเกิดอะไรขึ้นเมื่อเกิดข้อผิดพลาด?

- **ส่ง SignalR ไม่สำเร็จหลังบันทึกลง DB แล้ว**: `ShowAsync` ดักจับ Exception แล้วบันทึก Warning โดยไม่ทำให้ `NotifyAsync` ล้มเหลว เพราะการแจ้งเตือนถูกเก็บถาวรใน PostgreSQL แล้ว พนักงานจะเห็นเมื่อโหลดหน้าใหม่หรือเชื่อมต่อ SignalR ใหม่
- **ขอบเขตความเป็นส่วนตัว**: `LeaveEvent` จงใจไม่ใส่ฟิลด์ `Reason` ของพนักงาน (ซึ่งอาจมีข้อมูลสุขภาพ) ทำให้ตาราง `notifications."Notifications"` ไม่เก็บเหตุผลส่วนตัวของพนักงาน

## วิธีตรวจสอบ

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~NotificationServiceTests|FullyQualifiedName~A_decision_reaches_the_employee_who_is_online_once"
```

ผลลัพธ์ที่คาดหวัง: Unit test และเทสต์ Replay บน Kafka ยืนยันว่าการส่ง `LeaveEvent.Id` เดิมซ้ำจะสร้างแถวในฐานข้อมูลและส่ง SignalR เพียงครั้งเดียว

หัวข้อที่เกี่ยวข้อง · [Kafka Consumer และ Dead-Letter Topic](kafka-consumer-and-dead-letters.md) · [SignalR และ Redis Backplane](signalr-and-redis-backplane.md)

---

ก่อนหน้า · [Kafka Consumer และ Dead-Letter Topic](kafka-consumer-and-dead-letters.md) · ถัดไป · [SignalR และ Redis Backplane](signalr-and-redis-backplane.md)
