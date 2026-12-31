# Pessimistic Locking and Deadlocks

[README](../../README.md#concurrency) · [Guide](../concepts.md#step-3-team-leave-limit-and-concurrency) · Leave Domain & Concurrency

## How do row locks, strict lock ordering, and automatic retries prevent double-spending leave days?

Imagine Suda has 5 annual leave days left and opens two tabs (or a script fires 20 parallel requests) for different dates. Without locking, all 20 requests could read `AnnualLeaveBalance == 5` under PostgreSQL's default `READ COMMITTED` isolation and approve more days than she owns. Even worse, if a manager approves a request at the exact millisecond Suda cancels it, one could restore days while the other approves the request.

The backend prevents all of these races with **pessimistic row locks (`SELECT ... FOR UPDATE`)** acquired in a **strict global lock order** inside `ITransactionRunner.RunAsync`:
1. `leave."EmployeeProfiles"` (sorted by `"UserId"` when locking multiple employees)
2. `leave."ManagerProfiles"` (only when checking/updating the team leave limit)
3. `leave."LeaveRequests"` (sorted by `"EmployeeId", "Id"` in batch expiry)

```mermaid
flowchart LR
    Tx["ITransactionRunner.RunAsync\n(Clear ChangeTracker + BeginTransaction)"] --> L1["1. Lock EmployeeProfiles\nORDER BY UserId FOR UPDATE"]
    L1 --> L2["2. Lock ManagerProfile\nFOR UPDATE (if team limit applies)"]
    L2 --> L3["3. Lock LeaveRequests\nFOR UPDATE"]
    L3 --> Check["Validate rules & mutate state"]
    Check --> Commit["Commit + wake OutboxSignal"]
    L3 -. "40P01 Deadlock detected" .-> Retry["EF Core Execution Strategy\nRetries up to 3x + SharedMetrics"]
    Retry -.-> Tx
```

## How the project implements it

[LeaveRequestRepository.cs · L18–34](../../backend/Modules/LeaveManagement.Leave/LeaveRequestRepository.cs#L18-L34)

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

Every write path (`CreateAsync`, `UpdateAsync`, `CancelAsync`, `DecideAsync`, and `LeaveRequestExpiryService`) acquires `EmployeeProfiles` first and `LeaveRequests` last. Notice `SELECT *, xmin` in `LockLeaveRequestAsync` so EF Core populates the PostgreSQL system column `xmin` into `LeaveRequest.Version`.

[TransactionRunner.cs · L12–38](../../backend/Modules/LeaveManagement.Shared/Data/TransactionRunner.cs#L12-L38)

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

`DatabaseExtensions.UseLeaveDatabase` configures `EnableRetryOnFailure(3, TimeSpan.FromSeconds(1), null)`. Because Npgsql classifies PostgreSQL deadlocks (`40P01`) as transient, `TransactionRunner` clears the EF Core `ChangeTracker` (preventing stale cached entities from shadowing fresh locked rows), increments `leave.transaction.retries`, and retries the delegate cleanly. Because the delegate may execute more than once, services never send Kafka messages or SignalR pushes from inside `RunAsync`—only database writes and `IOutbox.Add`.

## What happens when it fails?

- **Deadlock**: PostgreSQL aborts one transaction; `TransactionRunner` retries up to 3 times and increments `leave.transaction.retries`. Meanwhile, PostgreSQL logs lock waits longer than 1 second (`log_lock_waits=on`), and the `Deadlocks` Prometheus alert fires if `pg_stat_database_deadlocks` increases.
- **Transient exhaustion**: If all 3 retries fail, the exception bubbles up to `GlobalExceptionHandlingMiddleware`, returning `500 UNHANDLED_EXCEPTION` with all changes rolled back.

## What to check

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~LeaveRequestConcurrencyTests"
```

Expected result: All 10 concurrency tests pass against real PostgreSQL 16 (including 20 simultaneous requests spending a 5-day balance, simultaneous approve vs. cancel, and an intentional opposite-order deadlock retry test).

Related · [Optimistic Concurrency with xmin](optimistic-concurrency-xmin.md) · [Team Leave Limit](team-leave-limit.md)

---

Previous · [Team Leave Limit](team-leave-limit.md) · Next · [Optimistic Concurrency with xmin](optimistic-concurrency-xmin.md)
