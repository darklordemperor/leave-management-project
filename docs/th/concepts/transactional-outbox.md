# Transactional Outbox (ตารางส่งออกอีเวนต์ใน Transaction เดียว)

[README](../../../README.th.md#ระบบอีเวนต์-events) · [คู่มือฉบับเดินเรื่อง](../concepts.md#ขั้นตอนที่-5-อีเวนต์แบบอะซิงโครนัสและการแจ้งเตือนสด) · อีเวนต์และการแจ้งเตือนเรียลไทม์

## การอนุมัติใบลายังทำงานสำเร็จขณะ Kafka ล่ม และส่งอีเวนต์ตามลำดับเมื่อ Kafka กลับมาได้อย่างไร?

หาก `LeaveRequestService.ApproveAsync` บันทึกลง PostgreSQL แล้วส่งเข้า Kafka โดยตรง จะเกิดปัญหา 2 อย่าง:
1. หาก Kafka ล่มชั่วคราว ผู้จัดการจะอนุมัติใบลาไม่ได้เลย
2. หาก PostgreSQL Commit สำเร็จแล้วเซิร์ฟเวอร์ดับก่อนส่งเข้า Kafka การอนุมัติจะถูกบันทึกแต่จะไม่มีการแจ้งเตือนส่งถึงพนักงานเลย

รูปแบบ **Transactional Outbox** แก้ทั้งสองปัญหา: ภายใน PostgreSQL Transaction เดียวกันที่อัปเดต `LeaveRequests` และ `EmployeeProfiles` เซอร์วิสจะเพิ่มแถว `LeaveEvent` ลงใน `messaging."OutboxEvents"` หลัง Commit สำเร็จ `TransactionRunner` จะปลุก `OutboxPublisher` ผ่าน `OutboxSignal` จากนั้น `OutboxPublisher` ขอ PostgreSQL Transaction Advisory Lock (`pg_try_advisory_xact_lock(7201001)`) ส่งข้อความที่ยังไม่เผยแพร่เข้า Kafka โดยจัดกลุ่มตาม `Key` (`EmployeeId`) เพื่อรักษาลำดับต่อพนักงาน แล้วบันทึก `PublishedAt`

```mermaid
flowchart LR
    Tx["DB Transaction\nLeaveRequest + Balance +\nOutboxEvent (PublishedAt = NULL)"] -->|Commit| Sig["OutboxSignal.EventsSaved()"]
    Sig --> Pub["OutboxPublisher\npg_try_advisory_xact_lock(7201001)"]
    Pub --> Group["จัดกลุ่มตาม Key (EmployeeId)\nขนานข้ามคน แต่เรียงลำดับในคนเดียวกัน"]
    Group --> Kafka["Kafka topic: leave-events\n(แนบ header traceparent)"]
    Kafka -->|Ack| Mark["UPDATE OutboxEvents\nSET PublishedAt = UtcNow"]
    Mark -. "ครบ 7 วัน" .-> Clean["ล้างข้อมูลรายชั่วโมง\nDELETE PublishedAt < now - 7d"]
```

## การทำงานในโปรเจกต์นี้

[OutboxRepository.cs · L33–41](../../../backend/Modules/LeaveManagement.Shared/Messaging/OutboxRepository.cs#L33-L41)

```csharp
    public async Task<bool> TryLockForPublishingAsync(CancellationToken cancellationToken)
    {
        // An instance that hangs loses its connection and with it the lock. Longer than Kafka may take to answer
        await dbContext.Database.ExecuteSqlAsync(
            $"SET LOCAL idle_in_transaction_session_timeout = '60s'", cancellationToken);
        return (await dbContext.Database
            .SqlQuery<bool>($"""SELECT pg_try_advisory_xact_lock({PublisherLock}) AS "Value" """)
            .ToListAsync(cancellationToken)).Single();
    }
```

เมื่อมี API 2 Replica รันพร้อมกัน `pg_try_advisory_xact_lock(7201001)` รับประกันว่า **จะมีเพียง Replica เดียวที่ส่ง Outbox ในแต่ละขณะ** ป้องกันการส่งแซงลำดับข้ามอินสแตนซ์ และ `idle_in_transaction_session_timeout = '60s'` ช่วยให้หากอินสแตนซ์หนึ่งค้าง การเชื่อมต่อและล็อกจะหลุดอัตโนมัติให้อินสแตนซ์ที่ปกติรับช่วงต่อ

[OutboxPublisher.cs · L113–148](../../../backend/Modules/LeaveManagement.Shared/Messaging/OutboxPublisher.cs#L113-L148)

```csharp
    /// <summary>Employees do not wait for each other, but the events of one go out one after the other.</summary>
    private async Task<IReadOnlyCollection<long>> SendAsync(
        IReadOnlyList<OutboxEvent> events,
        CancellationToken cancellationToken)
    {
        ConcurrentBag<long> sent = [];
        ConcurrentBag<string> errors = [];

        await Task.WhenAll(events.GroupBy(e => e.Key).Select(async eventsOfOne =>
        {
            foreach (var next in eventsOfOne)
            {
                using var traced = SuppressInstrumentationScope.Begin(false);
                using var activity = MessageTraces.StartPublish(next.Type, next.TraceParent);
                try
                {
                    await producer.ProduceAsync(next.Topic, ToMessage(next, activity?.Id), cancellationToken);
                    sent.Add(next.Sequence);
                }
                catch (KafkaException ex)
                {
                    // The later ones must not overtake it
                    errors.Add(ex.Error.Reason);
                    break;
                }
            }
        }));

        if (errors.TryPeek(out var error))
        {
            logger.LogWarning(
                "Kafka took {Sent} of {Count} events, the others wait in the outbox: {Error}", sent.Count, events.Count, error);
        }

        return sent;
    }
```

อีเวนต์ถูกจัดกลุ่มตาม `Key` (`EmployeeId`) พนักงานคนละคนส่งขนานกันผ่าน `Task.WhenAll` แต่สำหรับพนักงานคนเดียวกันจะส่งเรียงตามลำดับ และหากเกิด `KafkaException` จะ `break` ทันทีเพื่อไม่ให้อีเวนต์ทีหลังแซงหน้า ทุกชั่วโมง `DeleteOldAsync` จะลบแถวที่เผยแพร่แล้วเกิน **7 วัน**

## จะเกิดอะไรขึ้นเมื่อเกิดข้อผิดพลาด?

- **Kafka ออฟไลน์**: การบันทึกใบลายังทำงานปกติ อีเวนต์รออยู่ใน `messaging."OutboxEvents"` ตัว `OutboxPublisher` ลองส่งใหม่ทุก 5 วินาทีและอัปเดต Gauge `leave.outbox.pending` กับ `leave.outbox.oldest.age` หากมีแถวค้างเกิน 60 วินาที Prometheus Alert `OutboxStuck` จะทำงาน
- **เซิร์ฟเวอร์ดับหลัง Kafka รับแล้วแต่ก่อน `MarkPublishedAsync`**: เมื่อเปิดใหม่ `OutboxPublisher` จะส่งซ้ำอีกครั้ง (**At-least-once delivery**) ซึ่งฝั่ง Consumer มีระบบกันซ้ำด้วย `EventId`

## วิธีตรวจสอบ

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~OutboxPublisherTests"
```

ผลลัพธ์ที่คาดหวัง: เทสต์ยืนยันการส่งเป็นชุด การล็อก Advisory Lock ไม่ให้ชนกัน การรักษาลำดับเมื่อ Kafka ล้มเหลวบางส่วน และการล้างข้อมูลเก่า 7 วัน

หัวข้อที่เกี่ยวข้อง · [Kafka Consumer และ Dead-Letter Topic](kafka-consumer-and-dead-letters.md) · [การแจ้งเตือนแบบ Idempotent](idempotent-notifications.md)

---

ก่อนหน้า · [ดัชนีและแผนการคิวรี](indexes-and-query-plans.md) · ถัดไป · [Kafka Consumer และ Dead-Letter Topic](kafka-consumer-and-dead-letters.md)
