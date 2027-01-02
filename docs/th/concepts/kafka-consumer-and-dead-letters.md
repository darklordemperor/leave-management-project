# Kafka Consumer และ Dead-Letter Topic (Kafka Consumer and Dead Letters)

[README](../../../README.th.md#ระบบอีเวนต์-events) · [คู่มือฉบับเดินเรื่อง](../concepts.md#ขั้นตอนที่-5-อีเวนต์แบบอะซิงโครนัสและการแจ้งเตือนสด) · อีเวนต์และการแจ้งเตือนเรียลไทม์

## `LeaveEventConsumer` ลองทำซ้ำเมื่อเกิดปัญหาชั่วคราว และแยกข้อความเสียไปไว้ Dead-Letter Topic ได้อย่างไร?

ข้อความ JSON ที่เสียหายเพียงข้อความเดียวใน Partition ของ Kafka ไม่ควรทำให้การแจ้งเตือนของพนักงานทุกคนที่ต่อคิวอยู่หยุดชะงัก แต่ในทางกลับกัน หาก PostgreSQL รีสตาร์ต 15 วินาที Consumer ก็ **ห้าม** ทิ้งอีเวนต์ที่ดีทั้งหมดลง Dead-Letter Topic แต่ต้องรอจนฐานข้อมูลกลับมา

`LeaveEventConsumer` เข้าร่วม Consumer Group ชื่อ `leave-notifications` (`EnableAutoOffsetStore = false`, `SessionTimeoutMs = 10_000`) และเรียก `StoreOffset` **หลังจาก** `ProcessAsync` ทำสำเร็จหรือย้ายไป Dead-Letter แล้วเท่านั้น โดยแยกจัดการ 3 กรณี:
1. **JSON อ่านไม่ได้ (`JsonException`)**: ส่งเข้า `leave-events.notifications.dlt` ทันทีพร้อม Header `error`
2. **ฐานข้อมูลติดต่อไม่ได้ชั่วคราว (`NpgsqlException { IsTransient: true }`)**: ลองใหม่ไปเรื่อย ๆ แบบ Exponential Backoff (สูงสุด 30 วินาที) เพื่อไม่ให้เสียอีเวนต์
3. **ข้อผิดพลาดถาวรอื่น ๆ**: ลองซ้ำสูงสุด **4 ครั้ง** แบบ Exponential Backoff (`1s`, `2s`, `4s`...) แล้วส่งไป `leave-events.notifications.dlt` เพื่อให้คิวเดินต่อได้

```mermaid
flowchart TD
    Msg["รับข้อความจาก leave-events\n(group: leave-notifications)"] --> Handle["NotificationService.NotifyAsync"]
    Handle -->|สำเร็จ| Store["consumer.StoreOffset(result)"]
    Handle -->|Exception| Check{"JsonException หรือ\n(attempt >= 4 และ !IsDatabaseAway)?"}
    Check -->|ไม่ใช่| Backoff["รอ Exponential Backoff\n(สูงสุด 30s) แล้วลองใหม่"]
    Backoff --> Handle
    Check -->|ใช่| DLT["ส่งเข้า leave-events.notifications.dlt\nheader: error = ข้อความสาเหตุ\nmetric: leave.events.dead_lettered"]
    DLT --> Store
```

## การทำงานในโปรเจกต์นี้

[LeaveEventConsumer.cs · L86–107](../../../backend/Modules/LeaveManagement.Notifications/LeaveEventConsumer.cs#L86-L107)

```csharp
    private async Task ProcessAsync(Message<string, string> message, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await NotifyAsync(message, cancellationToken);
                return;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                var hopeless = ex is JsonException || (attempt >= MaxAttempts && !IsDatabaseAway(ex));
                if (hopeless && await TryDeadLetterAsync(message, ex, cancellationToken))
                {
                    return;
                }

                logger.LogWarning(ex, "Attempt {Attempt} to handle a leave event failed.", attempt);
                await Task.Delay(Min(TimeSpan.FromSeconds(Math.Pow(2, Math.Min(attempt - 1, 10))), MaxDelay), cancellationToken);
            }
        }
    }
```

จุดสำคัญคือ `if (hopeless && await TryDeadLetterAsync(...))` หาก Kafka เองติดต่อไม่ได้ขณะพยายามเขียนลง DLT ตัว `TryDeadLetterAsync` จะคืน `false` ทำให้ Consumer **ไม่เลื่อน Offset** และจะกลับมาลองใหม่แทนที่จะทำข้อความหาย

[LeaveEventConsumer.cs · L163–175](../../../backend/Modules/LeaveManagement.Notifications/LeaveEventConsumer.cs#L163-L175)

```csharp
    /// <summary>Then every event would fail, and waiting is better than giving all of them up.</summary>
    private static bool IsDatabaseAway(Exception? exception)
    {
        for (; exception is not null; exception = exception.InnerException)
        {
            if (exception is NpgsqlException { IsTransient: true })
            {
                return true;
            }
        }

        return false;
    }
```

การไล่ตรวจ `InnerException` ช่วยดักจับ `DbUpdateException` ของ EF Core ที่ห่อหุ้ม `NpgsqlException` แบบชั่วคราวไว้ด้านใน

## จะเกิดอะไรขึ้นเมื่อเกิดข้อผิดพลาด?

- **ข้อความถูกส่งไป Dead-Letter**: บันทึกใน `notifications."DeadLetters"` และคัดลอกไป `leave-events.notifications.dlt` พร้อมเพิ่มตัวนับ `leave_events_dead_lettered_total` ทำให้ Alert `DeadLetters` ทำงาน HR อ่านสาเหตุในหน้าผู้ดูแลระบบและลองอีกครั้งได้ที่นั่น (`POST /api/failed-events/{id}/retry`) รหัสของอีเวนต์กันไม่ให้แจ้งเตือนซ้ำ
- **Replica หนึ่งดับ**: ด้วย `SessionTimeoutMs = 10_000` และ 3 Partition บน `leave-events` อินสแตนซ์ที่เหลือจะรับช่วง Partition ต่อภายใน ~10 วินาที

## วิธีตรวจสอบ

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~EventDeliveryTests"
```

ผลลัพธ์ที่คาดหวัง: เทสต์ End-to-End บน Testcontainers Kafka ยืนยันการส่งปกติ การกันซ้ำเมื่อส่งซ้ำ และการแยกข้อความ JSON เสีย/อักขระ NUL ลง DLT โดยไม่บล็อกอีเวนต์ถัดไป

หัวข้อที่เกี่ยวข้อง · [Transactional Outbox](transactional-outbox.md) · [การแจ้งเตือนแบบ Idempotent](idempotent-notifications.md) · [สัญญาข้อมูล Leave Event](../events/leave-events.md)

---

ก่อนหน้า · [Transactional Outbox](transactional-outbox.md) · ถัดไป · [การแจ้งเตือนแบบ Idempotent](idempotent-notifications.md)
