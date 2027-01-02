# Kafka Consumer and Dead Letters

[README](../../README.md#events) · [Guide](../concepts.md#step-5-asynchronous-events-and-live-notifications) · Events & Realtime Notifications

## How does `LeaveEventConsumer` retry transient errors and isolate poison messages to a dead-letter topic?

A single corrupted JSON message or unparseable payload in a Kafka partition must never permanently stall notifications for every employee behind it. At the same time, if PostgreSQL restarts for 15 seconds, the consumer must **not** throw away valid events into a dead-letter topic—it should wait until the database returns.

`LeaveEventConsumer` joins the `leave-notifications` consumer group (with `EnableAutoOffsetStore = false` and `SessionTimeoutMs = 10_000`), calls `StoreOffset` **only after** `ProcessAsync` succeeds or dead-letters the message, and distinguishes three failure modes:
1. **Unparseable JSON (`JsonException`)**: Immediately dead-lettered to `leave-events.notifications.dlt` with an `error` header.
2. **Database unreachable (`NpgsqlException { IsTransient: true }`)**: Retried indefinitely with exponential backoff capped at 30 seconds so events are never lost during a DB blip.
3. **Other persistent errors**: Retried up to **4 attempts** with exponential backoff (`1s`, `2s`, `4s`...), then sent to `leave-events.notifications.dlt` so the partition keeps moving.

```mermaid
flowchart TD
    Msg["Consume from leave-events\n(group: leave-notifications)"] --> Handle["NotificationService.NotifyAsync"]
    Handle -->|Success| Store["consumer.StoreOffset(result)"]
    Handle -->|Exception| Check{"JsonException OR\n(attempt >= 4 AND !IsDatabaseAway)?"}
    Check -->|No| Backoff["Exponential backoff\n(max 30s) & retry"]
    Backoff --> Handle
    Check -->|Yes| DLT["Produce to leave-events.notifications.dlt\nheader: error = base message\nmetric: leave.events.dead_lettered"]
    DLT --> Store
```

## How the project implements it

[LeaveEventConsumer.cs · L86–107](../../backend/Modules/LeaveManagement.Notifications/LeaveEventConsumer.cs#L86-L107)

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

Notice the crucial safeguard: `if (hopeless && await TryDeadLetterAsync(...))`. If Kafka itself is unreachable when trying to write the dead letter, `TryDeadLetterAsync` returns `false`, so the consumer does **not** advance the offset and retries later instead of dropping the message.

[LeaveEventConsumer.cs · L163–175](../../backend/Modules/LeaveManagement.Notifications/LeaveEventConsumer.cs#L163-L175)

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

Walking the inner exception chain catches EF Core `DbUpdateException` wrappers around transient `NpgsqlException` connectivity errors.

## What happens when it fails?

- **Dead-lettered event**: Is saved in `notifications."DeadLetters"` and copied to `leave-events.notifications.dlt`, and increments `leave_events_dead_lettered_total` (observable counter), firing the `DeadLetters` Prometheus alert. HR admins read the reason in the admin area and try the event again there (`POST /api/failed-events/{id}/retry`). The id of the event keeps a second notification away.
- **Consumer replica dies**: With `SessionTimeoutMs = 10_000` and 3 partitions on `leave-events`, the surviving API replica takes over its partitions within ~10 seconds.

## What to check

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~EventDeliveryTests"
```

Expected result: End-to-end tests with Testcontainers Kafka verify normal delivery, redelivery deduplication, and dead-letter isolation of malformed JSON and NUL-byte payloads without blocking subsequent events.

Related · [Transactional Outbox](transactional-outbox.md) · [Idempotent Notifications](idempotent-notifications.md) · [Leave Event Contract](../events/leave-events.md)

---

Previous · [Transactional Outbox](transactional-outbox.md) · Next · [Idempotent Notifications](idempotent-notifications.md)
