# Team Leave Limit

[README](../../README.md#leave-limit-of-a-team) · [Guide](../concepts.md#step-3-team-leave-limit-and-concurrency) · Leave Domain & Concurrency

## How does a manager cap how many teammates can be away on the same day without blocking sick leave?

A small engineering team of five cannot have four people on vacation on the same Tuesday. However, checking the team headcount loosely in memory would fail when two teammates click **Submit** at the exact same millisecond.

A manager can set `MaxAwayPerDay` on their `ManagerProfile` (`PUT /api/team/leave-limit`, or `null` for unlimited). Whenever a managed employee submits or edits an `Annual` or `Personal` leave request, the API locks the manager's profile row (`SELECT ... FOR UPDATE`), counts teammates who already have a `Pending` or `Approved` non-sick request on each boundary day, and rejects the request with `409 TEAM_DAY_FULL` (including the first full date) if the cap is reached.

```mermaid
flowchart TD
    Req["Employee submits/updates leave"] --> IsSick{"type does not count\n(Sick, or set by HR)\nor no Manager?"}
    IsSick -->|Yes| Skip["Skip team cap check"]
    IsSick -->|No| LockMgr["Lock ManagerProfile\n(SELECT ... FOR UPDATE)"]
    LockMgr --> HasCap{"MaxAwayPerDay != null?"}
    HasCap -->|No| Skip
    HasCap -->|Yes| Scan["TeamCalendar.FirstFullDay\n(Pending + Approved non-sick teammates)"]
    Scan -->|Full day found| Err["409 TEAM_DAY_FULL\n(returns exact date)"]
    Scan -->|Slots available| Reserve["Reserve slot immediately\n(Pending counts toward cap)"]
```

## How the project implements it

[TeamCalendar.cs · L9–37](../../backend/Modules/LeaveManagement.Leave/Domain/TeamCalendar.cs#L9-L37)

```csharp
/// <summary>
/// Free days of the employee who asks and public holidays are never full. Who is on leave counts as away on every day of it.
/// </summary>
internal static class TeamCalendar
{
    /// <summary>The first day of a period on which the most people allowed are away already.</summary>
    public static DateOnly? FirstFullDay(
        IReadOnlyCollection<AwayPeriod> away,
        DateOnly startDate,
        DateOnly endDate,
        int maxAwayPerDay,
        IReadOnlySet<DateOnly>? holidays = null,
        int workingDays = WorkWeek.MondayToFriday)
    {
        // The number of people only grows on a day when somebody leaves, so the other days need no look. A period can be long.
        // Who leaves on a free day or holiday is missed from the next working day on
        return away
            .Select(period => period.StartDate)
            .Where(day => day > startDate)
            .Append(startDate)
            .Select(day => FirstWorkingDayFrom(day, endDate, holidays, workingDays))
            .Where(day => day.HasValue)
            .Select(day => day!.Value)
            .Distinct()
            .Order()
            .Where(day => away.Count(period => period.Contains(day)) >= maxAwayPerDay)
            .Select(day => (DateOnly?)day)
            .FirstOrDefault();
    }
```

Instead of looping over every single calendar day of a potentially long request, `TeamCalendar.FirstFullDay` checks only `startDate` and the `StartDate` of overlapping teammate periods inside `[startDate, endDate]`, because concurrency can only increase on a day someone starts leave. Days on which the person who asks does not work, and public holidays, are never full: a start on such a day is checked on their next working day instead. Everybody works Monday to Friday unless HR sets other days.

[TeamRepository.cs · L23–49](../../backend/Modules/LeaveManagement.Leave/TeamRepository.cs#L23-L49)

```csharp
    public async Task<ManagerProfile?> LockManagerProfileAsync(Guid userId, CancellationToken cancellationToken)
    {
        var profiles = await dbContext.ManagerProfiles
            .FromSql($"""SELECT * FROM leave."ManagerProfiles" WHERE "UserId" = {userId} FOR UPDATE""")
            .ToListAsync(cancellationToken);
        return profiles.SingleOrDefault();
    }

    public async Task<IReadOnlyList<AwayPeriod>> ListAwayAsync(
        Guid managerId,
        DateOnly from,
        DateOnly to,
        Guid employeeId,
        CancellationToken cancellationToken)
    {
        var team = dbContext.EmployeeProfiles.Where(profile => profile.ManagerId == managerId);
        var withoutLimit = dbContext.LeaveTypes.Where(type => !type.CountsForTeamLimit);
        return await dbContext.LeaveRequests
            .Where(request =>
                (request.Status == LeaveRequestStatus.Pending || request.Status == LeaveRequestStatus.Approved)
                && request.LeaveType != LeaveType.Sick
                && !withoutLimit.Any(type => type.Name == request.LeaveType)
                && request.EmployeeId != employeeId
                && request.StartDate <= to
                && request.EndDate >= from
                && team.Any(profile => profile.UserId == request.EmployeeId))
            .Select(request => new AwayPeriod(request.StartDate, request.EndDate))
            .ToListAsync(cancellationToken);
    }
```

`LockManagerProfileAsync` serializes all concurrent leave submissions for the same team. `ListAwayAsync` excludes `Sick` leave, types that HR set not to count, and the calling employee's own requests, and relies on the partial index on `("EmployeeId", "EndDate") WHERE "Status" IN (0, 1)` to stay fast while holding the lock.

## What happens when it fails?

- **Day full**: Returns `409 Conflict` with code `TEAM_DAY_FULL` and message `"Too many people of your team are away on yyyy-MM-dd"`. The employee's balance is untouched.
- **Lowering the limit later**: `TeamService.SetLimitAsync` locks `ManagerProfile` so in-flight requests finish against the old cap. Existing `Pending` or `Approved` requests are grandfathered in and never automatically cancelled.
- **Database constraint**: `CK_ManagerProfiles_MaxAwayPerDay` requires `MaxAwayPerDay > 0` when non-null.

## What to check

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~TeamLeaveLimitTests"
```

Expected result: Tests confirm concurrent teammate submissions never exceed `MaxAwayPerDay`, sick leave bypasses the cap, free days are never full, cancelling/rejecting frees a slot, and `/api/leave-availability` reports full days.

Related · [Pessimistic Locking and Deadlocks](pessimistic-locking-and-deadlocks.md) · [Optimistic UI and Date Filtering](optimistic-ui-and-date-filtering.md)

---

Previous · [Leave Request Lifecycle](leave-request-lifecycle.md) · Next · [Pessimistic Locking and Deadlocks](pessimistic-locking-and-deadlocks.md)
