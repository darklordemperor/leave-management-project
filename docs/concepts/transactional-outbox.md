# Transactional Outbox

[README](../../README.md#events) · [Guide](../concepts.md#step-5-asynchronous-events-and-live-notifications) · Events & Realtime Notifications

## How can leave decisions succeed while Kafka is offline and publish in order once it returns?

If `LeaveRequestService.ApproveAsync` wrote to PostgreSQL and then called Kafka directly, two bugs would happen:
1. If Kafka were temporarily down, managers could not approve leave requests at all.
2. If PostgreSQL committed and the process crashed before Kafka accepted the message, the approval would be saved forever with no notification ever sent.

The **Transactional Outbox** pattern fixes both. Inside the same PostgreSQL transaction that updates `LeaveRequests` and `EmployeeProfiles`, the service inserts a `LeaveEvent` row into `messaging."OutboxEvents"`. After commit, `TransactionRunner` wakes `OutboxPublisher` via `OutboxSignal`. `OutboxPublisher` acquires a PostgreSQL transaction advisory lock (`pg_try_advisory_xact_lock(7201001)`), publishes unpublished rows to Kafka grouped by `Key` (`EmployeeId`) to preserve per-employee order, and stamps `PublishedAt`.

```mermaid
flowchart LR
    Tx["DB Transaction\nLeaveRequest + Balance +\nOutboxEvent (PublishedAt = NULL)"] -->|Commit| Sig["OutboxSignal.EventsSaved()"]
    Sig --> Pub["OutboxPublisher\npg_try_advisory_xact_lock(7201001)"]
    Pub --> Group["Group by Key (EmployeeId)\nParallel across employees,\nsequential per employee"]
    Group --> Kafka["Kafka topic: leave-events\n(with traceparent header)"]
    Kafka -->|Ack| Mark["UPDATE OutboxEvents\nSET PublishedAt = UtcNow"]
    Mark -. "After 7 days" .-> Clean["Hourly cleanup\nDELETE PublishedAt < now - 7d"]
```

## How the project implements it

[OutboxRepository.cs · L33–41](../../backend/Modules/LeaveManagement.Shared/Messaging/OutboxRepository.cs#L33-L41)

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

With two API replicas running, `pg_try_advisory_xact_lock(7201001)` ensures **only one replica publishes outbox batches at a time**, preventing out-of-order publication across replicas. Setting `idle_in_transaction_session_timeout = '60s'` ensures a hung instance automatically loses its connection and lock so the healthy replica takes over.

[OutboxPublisher.cs · L113–148](../../backend/Modules/LeaveManagement.Shared/Messaging/OutboxPublisher.cs#L113-L148)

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

Events are grouped by `Key` (`EmployeeId`). Different employees publish concurrently via `Task.WhenAll`, while events for the same employee publish strictly sequentially—and if one fails with `KafkaException`, `break` stops later events for that employee from overtaking it. Every hour, `DeleteOldAsync` purges published rows older than **7 days**.

## What happens when it fails?

- **Kafka offline**: API writes keep succeeding normally. Unpublished rows accumulate in `messaging."OutboxEvents"`. `OutboxPublisher` retries every 5 seconds and updates `leave.outbox.pending` and `leave.outbox.oldest.age` gauges; Prometheus fires `OutboxStuck` if the oldest event waits longer than 60 seconds.
- **Crash after Kafka ack, before `MarkPublishedAsync`**: On restart, `OutboxPublisher` sends the row a second time (**at-least-once delivery**). Downstream consumers deduplicate by `EventId`.

## What to check

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~OutboxPublisherTests"
```

Expected result: Tests verify batch publishing, advisory-lock mutual exclusion, partial Kafka failure preservation of per-employee order, and 7-day cleanup.

Related · [Kafka Consumer and Dead Letters](kafka-consumer-and-dead-letters.md) · [Idempotent Notifications](idempotent-notifications.md)

---

Previous · [Indexes and Query Plans](indexes-and-query-plans.md) · Next · [Kafka Consumer and Dead Letters](kafka-consumer-and-dead-letters.md)
