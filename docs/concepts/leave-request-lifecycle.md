# Leave Request Lifecycle

[README](../../README.md#leave-request-state-machine) · [Guide](../concepts.md#step-2-submitting-and-editing-a-leave-request) · Leave Domain & Concurrency

## How does a leave request move from Pending to Approved, Rejected, Cancelled, or Expired while keeping balances accurate?

Suppose Suda has 10 annual leave days and submits a 3-day leave request. If the system waited until her manager approved it before reserving those 3 days, Suda could submit four overlapping or back-to-back 3-day requests while they are all still pending and end up with a negative balance.

Instead, the system reserves days **immediately upon submission** (moving Suda's annual balance from 10 to 7 while the request is `Pending`). Every request starts in `Pending` and moves to `Approved`, `Rejected`, `Cancelled`, or `Expired`. Only `Approved` can change once more: to `Cancelled`, when the employee asks before the leave starts and the manager agrees. Only `Rejected`, `Cancelled`, and `Expired` restore the reserved days back to `EmployeeProfile`.

```mermaid
stateDiagram-v2
    [*] --> Pending: Employee submits\n(deducts Annual/Sick balance)
    Pending --> Pending: Employee updates\n(restores old days, deducts new days)
    Pending --> Pending: Manager approves long leave,\nHR has to approve it too
    Pending --> Approved: Manager approves\n(balance stays deducted)
    Pending --> Rejected: Manager rejects with reason\n(restores balance)
    Pending --> Cancelled: Employee cancels\n(restores balance)
    Pending --> Expired: Hourly expiry job\n(restores balance)
    Approved --> Approved: Employee asks to cancel,\nor manager declines
    Approved --> Cancelled: Manager agrees to cancel\n(restores balance)
    Approved --> [*]
    Rejected --> [*]
    Cancelled --> [*]
    Expired --> [*]
```

*Note: `Personal` leave, and types that HR added without days per year, never consume or restore a numeric balance. Only the working days of the person are counted, Monday to Friday unless HR sets others (`LeaveRequest.CountWorkingDays`, `WorkWeek`), and the result is saved in `LeaveRequest.Days`, so a request always gives back exactly what it took.*

## How the project implements it

[EmployeeProfile.cs · L26–71](../../backend/Modules/LeaveManagement.Leave/Domain/EmployeeProfile.cs#L26-L71)

```csharp
    /// <summary>Takes the days from the balance, or returns false and changes nothing when there are too few.</summary>
    public bool TryTakeLeave(LeaveTypeDefinition leaveType, decimal days)
    {
        switch (leaveType.Name)
        {
            case LeaveType.Annual when AnnualLeaveBalance >= days:
                AnnualLeaveBalance -= days;
                return true;
            case LeaveType.Sick when SickLeaveBalance >= days:
                SickLeaveBalance -= days;
                return true;
            case LeaveType.Annual or LeaveType.Sick:
                return false;
        }

        if (leaveType.DefaultDays is not { } defaultDays)
        {
            return true;
        }

        var left = OtherLeaveBalances.GetValueOrDefault(leaveType.Name, defaultDays);
        if (left < days)
        {
            return false;
        }

        OtherLeaveBalances[leaveType.Name] = left - days;
        return true;
    }

    public void GiveLeaveBack(string leaveType, decimal days)
    {
        switch (leaveType)
        {
            case LeaveType.Annual:
                AnnualLeaveBalance += days;
                break;
            case LeaveType.Sick:
                SickLeaveBalance += days;
                break;
            // Taking the leave added the type, unless it has no balance
            case var other when OtherLeaveBalances.TryGetValue(other, out var left):
                OtherLeaveBalances[other] = left + days;
                break;
        }
    }
```

Balance math lives directly on the `EmployeeProfile` domain entity. New employees start with the days of the leave policy. The balances of leave types that HR added are in `OtherLeaveBalances`, a `jsonb` column of the same row, so the lock of the profile covers them too. When an employee edits a pending request (`UpdateAsync`), the service calls `GiveLeaveBack` for the previous request's type/days and then `TryTakeLeave` for the new type/days inside the same locked transaction.

[LeaveModel.cs · L14–20](../../backend/Modules/LeaveManagement.Leave/LeaveModel.cs#L14-L20)

```csharp
        modelBuilder.Entity<EmployeeProfile>(entity =>
        {
            entity.ToTable("EmployeeProfiles", table => table.HasCheckConstraint(
                "CK_EmployeeProfiles_LeaveBalances",
                """
                "AnnualLeaveBalance" >= 0 AND "SickLeaveBalance" >= 0
                """));
```

As a final safety net below application code, PostgreSQL enforces `CK_EmployeeProfiles_LeaveBalances` so no bug or manual SQL can ever commit a negative balance.

## What happens when it fails?

- **Insufficient balance**: `CreateAsync` or `UpdateAsync` returns `422 Unprocessable Entity` with code `INSUFFICIENT_BALANCE` and rolls back the transaction.
- **Invalid state transition**: Trying to approve, reject, update, or cancel a request that is no longer `Pending` returns `409 Conflict` with code `INVALID_STATE`. Asking to cancel approved leave adds `LEAVE_STARTED` and `CANCELLATION_PENDING`.
- **Activity log**: Every change, also cancelling and expiring, writes a row to `leave."ActivityLogs"` for HRAdmin auditing and emits a `LeaveEvent` to Kafka.
- **Cancelling in the UI**: `EmployeeLeaveComponent` shows a cancel button for `Pending` requests and asks for a confirmation. Approved leave that has not started has "Ask to cancel" instead. If the manager was faster, the API answers `409`, and the list loads again.

## What to check

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~LeaveRequestEndpointTests|FullyQualifiedName~LeaveRequestUpdateTests"
```

Expected result: Tests verify submission, updates, approvals, rejections (with 10–1000 character reason validation), cancellations, balance restoration, and terminal state rejection.

Related · [Team Leave Limit](team-leave-limit.md) · [Background Expiry Job](background-expiry-job.md)

---

Previous · [Refresh Token Rotation](refresh-token-rotation.md) · Next · [Team Leave Limit](team-leave-limit.md)
