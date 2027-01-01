# Background Expiry Job

[README](../../README.md#background-services) · [Guide](../concepts.md#step-6-background-expiration-and-hr-oversight) · Leave Domain & Concurrency

## How does `LeaveRequestExpiryService` expire stale requests across multiple replicas without restoring balances twice?

If a manager forgets to review a pending leave request for a month, Suda's leave days stay locked forever. An automated cleanup job is needed to expire stale pending requests, return her leave days, and notify her. However, Docker Compose runs **two API replicas**, meaning two expiry jobs can wake up on the exact same second—and Suda might also click **Cancel** at that very moment.

`LeaveRequestExpiryService` runs every **1 hour** using .NET's `PeriodicTimer`. It processes employees in bounded batches of **100** per transaction, locks `EmployeeProfiles` sorted by `UserId`, then re-queries and locks only still-`Pending` expired `LeaveRequests` (`ORDER BY "EmployeeId", "Id" FOR UPDATE`). If another replica or a user already changed a request while the job waited for locks, the second `WHERE "Status" = 0` check skips it automatically.

```mermaid
flowchart TD
    Timer["PeriodicTimer (1 hour)"] --> Find["Find up to 100 distinct EmployeeIds\nwith Pending & ExpiresAt <= UtcNow"]
    Find -->|0 found| Done["Sleep until next hour"]
    Find -->|Batch <= 100| Tx["TransactionRunner.RunAsync"]
    Tx --> L1["Lock EmployeeProfiles\nORDER BY UserId FOR UPDATE"]
    L1 --> L2["Lock LeaveRequests WHERE Pending\nAND ExpiresAt <= now FOR UPDATE"]
    L2 --> Mutate["Set Status=Expired, GiveLeaveBack,\nOutbox.Add(Expired)"]
    Mutate --> Commit["Commit + leave.operations metric"]
    Commit --> Find
```

## How the project implements it

[LeaveRequestExpiryService.cs · L28–62](../../backend/Modules/LeaveManagement.Leave/LeaveRequestExpiryService.cs#L28-L62)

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

Because `BackgroundService` is a singleton, it resolves scoped dependencies (`ILeaveRequestRepository`, `IOutbox`, `ITransactionRunner`) via `IServiceScopeFactory.CreateAsyncScope()`. Batching by 100 employees keeps lock durations short so live API traffic is not blocked.

[LeaveRequestExpiryService.cs · L65–90](../../backend/Modules/LeaveManagement.Leave/LeaveRequestExpiryService.cs#L65-L90)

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

The expiration deadline (`ExpiresAt`) is stamped onto each request at creation time using `LEAVE_REQUEST_EXPIRE_DAYS` (default `30`), so changing the environment variable later affects only new requests, and `LeaveEvent.ExpiryDays` accurately reports each request's own window.

## What happens when it fails?

- **Database or transient error**: Caught in `ProcessExpiredRequestsAsync`, logged, and counted via `metrics.ExpiryFailed()` (`leave_expiry_failures_total` observable counter). The `ExpiryJobFailing` Prometheus alert triggers if this counter increases over a 2-hour window. The job retries automatically on the next hourly tick.
- **Simultaneous replica runs or user cancel**: Because both acquire `EmployeeProfiles` then `LeaveRequests` in deterministic ID order and re-check `Status = Pending`, balances are restored at most once and exactly one `Expired` event is added to the outbox.
- **Other hourly work**: `LeaveMaintenanceService` follows the same pattern for last working days, carried-over days that expire, and old attachments. Its failures count in `leave_maintenance_failures_total`, with the alert `MaintenanceJobFailing`.

## What to check

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~LeaveRequestExpiryServiceTests|FullyQualifiedName~Two_expiry_jobs_at_the_same_time|FullyQualifiedName~Expiry_job_and_cancel_at_the_same_time"
```

Expected result: Tests confirm expired pending requests restore balances once, emit one `Expired` outbox event, and stay safe under concurrent replica runs and simultaneous cancellations.

Related · [Pessimistic Locking and Deadlocks](pessimistic-locking-and-deadlocks.md) · [Transactional Outbox](transactional-outbox.md)

---

Previous · [Idempotency and Overlap Protection](idempotency-and-overlap-protection.md) · Next · [Schema Ownership and Migrations](schema-ownership-and-migrations.md)
