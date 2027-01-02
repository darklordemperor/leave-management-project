# Idempotency and Overlap Protection

[README](../../README.md#concurrency) · [Guide](../concepts.md#step-2-submitting-and-editing-a-leave-request) · Leave Domain & Concurrency

## What stops double-clicks or overlapping date ranges from creating duplicate active requests?

If Suda clicks **Submit** twice on a slow connection—or retries a request whose response timed out—she should not end up with two active leave requests for March 10–12 and double-deducted balances. Similarly, she should not be able to request March 10–12 and March 11–14 at the same time. Yet if she **cancels** her March 10–12 request (or it **expires**), she must be allowed to submit March 10–12 again later.

The backend combines two defenses inside the locked `EmployeeProfile` transaction:
1. A deterministic SHA-256 **idempotency key** built from `employeeId | leaveType | startDate | endDate`, backed by a **partial unique index** in PostgreSQL that ignores `Cancelled` and `Expired` rows.
2. An **overlap query** checking `existing.StartDate <= endDate && existing.EndDate >= startDate` across all active (`Pending`, `Approved`, `Rejected`—wait: note `ActiveExcept` excludes only `Cancelled` and `Expired`) requests for that employee.

```mermaid
flowchart TD
    Sub["Create / Update Request\n(EmployeeProfile locked)"] --> Key["Compute SHA-256 IdempotencyKey\nemployeeId|leaveType|start|end"]
    Key --> Dup{"Active row with\nsame IdempotencyKey?"}
    Dup -->|Yes| C1["409 DUPLICATE_REQUEST"]
    Dup -->|No| Ov{"Active row overlapping\nStartDate..EndDate?"}
    Ov -->|Yes| C2["409 OVERLAPPING_REQUEST"]
    Ov -->|No| Save["Insert/Update row\n(DB partial unique index enforces uniqueness)"]
```

## How the project implements it

[LeaveRequestService.cs · L504–520](../../backend/Modules/LeaveManagement.Leave/LeaveRequestService.cs#L504-L520)

```csharp
    private async Task<LeaveOperationResult<LeaveRequestResponse>?> FindConflictAsync(
        Guid employeeId,
        string idempotencyKey,
        DateOnly startDate,
        DateOnly endDate,
        Guid? exceptId,
        CancellationToken cancellationToken)
    {
        if (await repository.ExistsByIdempotencyKeyAsync(idempotencyKey, exceptId, cancellationToken))
        {
            return LeaveOperationResult<LeaveRequestResponse>.Conflict("Duplicate request for same leave period");
        }

        return await repository.HasOverlapAsync(employeeId, startDate, endDate, exceptId, cancellationToken)
            ? LeaveOperationResult<LeaveRequestResponse>.Conflict("Overlapping request exists")
            : null;
    }
```

Because `EmployeeProfile` is already locked with `FOR UPDATE` before `FindConflictAsync` runs, two simultaneous requests from the same employee cannot slip past the overlap check in parallel. When updating an existing request, `exceptId` excludes the request being edited so it does not conflict with itself.

[LeaveModel.cs · L46–51](../../backend/Modules/LeaveManagement.Leave/LeaveModel.cs#L46-L51)

```csharp
            // A cancelled or expired request does not stop the employee from asking for the same days again
            entity.HasIndex(request => request.IdempotencyKey)
                .IsUnique()
                .HasFilter($"""
                    "Status" NOT IN ({(int)LeaveRequestStatus.Cancelled}, {(int)LeaveRequestStatus.Expired})
                    """);
```

The partial unique index mirrors `LeaveRequestRepository.ActiveExcept` (`Status != Cancelled && Status != Expired`). This guarantees database-level uniqueness for active requests while letting an employee re-submit the exact same dates after cancelling or expiring.

## What happens when it fails?

- **Exact duplicate**: Returns `409 Conflict` with code `DUPLICATE_REQUEST` (note: unlike HTTP `200` idempotent replay, this API rejects duplicates with `409`, which `LeaveRequestStore` maps to `"Duplicate request detected"`).
- **Overlapping period**: Returns `409 Conflict` with code `OVERLAPPING_REQUEST`.
- **Rejected requests note**: Because `ActiveExcept` and the partial unique index exclude only `Cancelled` and `Expired`, a `Rejected` request still blocks re-submitting the exact same or overlapping dates (verified in code at `LeaveRequestRepository.cs#L187-L193`).

## What to check

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~Simultaneous_overlapping_requests_create_only_one|FullyQualifiedName~A_cancelled_request_does_not_block_the_same_days"
```

Expected result: Five concurrent overlapping requests create exactly one row (`201 Created`) and four `409 Conflict` responses; cancelling a request allows re-submitting the same day.

Related · [Pessimistic Locking and Deadlocks](pessimistic-locking-and-deadlocks.md) · [Indexes and Query Plans](indexes-and-query-plans.md)

---

Previous · [Optimistic Concurrency with xmin](optimistic-concurrency-xmin.md) · Next · [Background Expiry Job](background-expiry-job.md)
