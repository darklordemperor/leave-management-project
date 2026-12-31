# Optimistic Concurrency with xmin

[README](../../README.md#concurrency) · [Guide](../concepts.md#step-4-manager-review-and-optimistic-versioning) · Leave Domain & Concurrency

## How does PostgreSQL `xmin` stop a manager from approving a request the employee just edited?

Pessimistic row locks protect operations while they run on the server, but a database lock cannot stay open while Somchai (the manager) reads a leave request on his screen for two minutes. Suppose Somchai opens Suda's request for 2 days in March (`version = 42`). Before he clicks **Approve**, Suda edits that same pending request to 5 days in April (`version` becomes `43`). Without a version check, Somchai would accidentally approve 5 days he never saw.

PostgreSQL automatically maintains a hidden 32-bit transaction ID column called **`xmin`** on every row, changing it on every `UPDATE`. EF Core maps `LeaveRequest.Version` (`uint`) to `xmin` using `.IsRowVersion()`. Clients send back the `version` they read; if the locked row's `Version` no longer matches, the API refuses the change with `409 CONCURRENT_MODIFICATION`.

```mermaid
sequenceDiagram
    participant E as Employee (Suda)
    participant M as Manager (Somchai)
    participant API as LeaveRequestService
    participant DB as leave."LeaveRequests"

    M->>API: GET /api/leave-requests (sees version=42, 2 days)
    E->>API: PUT /api/leave-requests/{id} (version=42, 5 days)
    API->>DB: Lock row -> Version==42 -> UPDATE (xmin becomes 43)
    API-->>E: 200 OK (version=43)
    M->>API: PATCH /api/leave-requests/{id}/approve?version=42
    API->>DB: Lock row -> reads Version==43
    API-->>M: 409 CONCURRENT_MODIFICATION
```

## How the project implements it

[LeaveModel.cs · L65–69](../../backend/Modules/LeaveManagement.Leave/LeaveModel.cs#L65-L69)

```csharp
            entity.Property(request => request.IdempotencyKey).HasMaxLength(128);
            entity.Property(request => request.Reason).HasMaxLength(LeaveRequest.MaxReasonLength);
            entity.Property(request => request.RejectionReason).HasMaxLength(LeaveRequest.MaxReasonLength);
            entity.Property(request => request.Version).IsRowVersion();
        });
```

With Npgsql EF Core 10, calling `.IsRowVersion()` on a `uint` property binds directly to PostgreSQL's built-in `xmin` system column—requiring no extra migration column or manual increment trigger.

[LeaveRequestService.cs · L144–147](../../backend/Modules/LeaveManagement.Leave/LeaveRequestService.cs#L144-L147)

```csharp
            if (leaveRequest.Version != request.Version)
            {
                return LeaveOperationResult<LeaveRequestResponse>.Conflict(ChangedMeanwhile);
            }
```

In `UpdateAsync`, `request.Version` is mandatory (`PUT /api/leave-requests/{id}`). In `ApproveAsync` and `RejectAsync` (`DecideAsync`), `version` is optional (`?version=` query parameter on approve, `version` body field on reject) so older API callers remain compatible while the Angular `LeaveRequestStore` always supplies `version` to guard against stale reads.

## What happens when it fails?

- **Stale version**: Returns `409 Conflict` with `{ "code": "CONCURRENT_MODIFICATION", "message": "Concurrent modification, please retry" }`.
- **Frontend rollback**: `LeaveRequestStore.approveOptimistic` immediately restores the optimistically removed row and displays `"Please refresh and retry"`.
- **Omitted version on decision**: If a direct API caller omits `version` on `/approve` or `/reject`, the decision applies to whatever the current `Pending` request contains.

## What to check

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~LeaveRequestUpdateTests"
```

Expected result: Tests verify that updating or approving/rejecting with a stale `version` returns `409 CONCURRENT_MODIFICATION`, while sending the updated `version` succeeds.

Related · [Pessimistic Locking and Deadlocks](pessimistic-locking-and-deadlocks.md) · [Optimistic UI and Date Filtering](optimistic-ui-and-date-filtering.md)

---

Previous · [Pessimistic Locking and Deadlocks](pessimistic-locking-and-deadlocks.md) · Next · [Idempotency and Overlap Protection](idempotency-and-overlap-protection.md)
