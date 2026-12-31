# Idempotent Notifications

[README](../../README.md#events) · [Guide](../concepts.md#step-5-asynchronous-events-and-live-notifications) · Events & Realtime Notifications

## What stops a redelivered Kafka event from creating a duplicate notification?

Because `OutboxPublisher` and Kafka provide **at-least-once delivery**, the same `Approved` event can arrive twice—for instance, if a replica crashed right after publishing to Kafka or during a consumer group rebalance, or if an operator replays an outbox row. Without deduplication, Suda would see two identical "Your leave request has been approved" alerts and an inflated unread badge count.

The `Notifications` module makes handling **idempotent** by reusing `LeaveEvent.Id` (a UUIDv7 generated when the event is created) as the primary key `"Id"` of `notifications."Notifications"`, and inserting with PostgreSQL's `ON CONFLICT ("Id") DO NOTHING`. SignalR push runs **only** when the insert actually inserted a new row (`rowsAffected > 0`).

```mermaid
sequenceDiagram
    participant K as Kafka (leave-events)
    participant NS as NotificationService
    participant DB as notifications."Notifications"
    participant Hub as SignalR Hub

    K->>NS: Deliver LeaveEvent (Id = E1, Approved)
    NS->>DB: INSERT ... ("Id" = E1) ON CONFLICT ("Id") DO NOTHING
    DB-->>NS: 1 row inserted
    NS->>Hub: Push ReceiveNotification to user group

    K->>NS: Redeliver LeaveEvent (Id = E1, Approved)
    NS->>DB: INSERT ... ("Id" = E1) ON CONFLICT ("Id") DO NOTHING
    DB-->>NS: 0 rows inserted (conflict ignored)
    Note over NS,Hub: Skips SignalR push — no duplicate row or toast
```

## How the project implements it

[NotificationService.cs · L18–40](../../backend/Modules/LeaveManagement.Notifications/NotificationService.cs#L18-L40)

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

`Describe` filters out employee self-actions (`Requested`, `Updated`, `Cancelled`) by returning `null`, turning only `Approved`, `Rejected`, and `Expired` into notifications.

[NotificationRepository.cs · L37–45](../../backend/Modules/LeaveManagement.Notifications/NotificationRepository.cs#L37-L45)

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

Using parameterized `ExecuteSqlAsync` with `ON CONFLICT ("Id") DO NOTHING` handles duplicate races atomically inside PostgreSQL without throwing primary-key violation exceptions or requiring a separate read-before-write check.

## What happens when it fails?

- **SignalR push fails after insert**: `ShowAsync` catches non-cancellation exceptions and logs a warning without failing `NotifyAsync`. Because the row is already durably saved in PostgreSQL, the employee still sees it on their next page load or reconnect.
- **Privacy boundary**: `LeaveEvent` deliberately omits the employee's `Reason` field (which may contain sensitive health information), so `notifications."Notifications"` never stores employee health reasons.

## What to check

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~NotificationServiceTests|FullyQualifiedName~A_decision_reaches_the_employee_who_is_online_once"
```

Expected result: Unit tests and the full Kafka replay test verify that redelivering the same `LeaveEvent.Id` produces exactly one database row and one SignalR message.

Related · [Kafka Consumer and Dead Letters](kafka-consumer-and-dead-letters.md) · [SignalR and Redis Backplane](signalr-and-redis-backplane.md)

---

Previous · [Kafka Consumer and Dead Letters](kafka-consumer-and-dead-letters.md) · Next · [SignalR and Redis Backplane](signalr-and-redis-backplane.md)
