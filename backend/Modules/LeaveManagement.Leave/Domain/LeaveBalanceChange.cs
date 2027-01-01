namespace LeaveManagement.Leave.Domain;

internal enum BalanceChangeReason
{
    /// <summary>What was there when the history began.</summary>
    Opening = 0,
    /// <summary>The days of a year, of a new employee, or of a new leave type.</summary>
    Entitlement = 1,
    /// <summary>Annual leave of the year before.</summary>
    CarriedOver = 2,
    LeaveTaken = 3,
    LeaveReturned = 4,
    /// <summary>A public holiday was added on a day of the leave.</summary>
    HolidayReturned = 5,
    AdjustedByHr = 6,
    /// <summary>Annual leave of the year before that was not used in time.</summary>
    CarryOverExpired = 7,
    /// <summary>The employment ends during the year, or HR changed when.</summary>
    LastDayChanged = 8,
    /// <summary>Time off for overtime.</summary>
    Overtime = 9,
    /// <summary>Time off for overtime that nobody took in time.</summary>
    OvertimeExpired = 10
}

/// <summary>One line of the history of a balance. Written with the change, and never changed later.</summary>
internal sealed class LeaveBalanceChange
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid EmployeeProfileId { get; init; }
    public int Year { get; init; }
    public required string LeaveType { get; init; }
    public decimal Days { get; init; }

    /// <summary>Null for a year that has not started, because its days are only known then.</summary>
    public decimal? DaysLeft { get; init; }

    public BalanceChangeReason Reason { get; init; }
    public Guid? LeaveRequestId { get; init; }
    public Guid ActorUserId { get; init; }
    public DateTime CreatedAt { get; init; }
}

/// <summary>Who changes a balance, when, and for which request.</summary>
internal sealed record BalanceChangeSource(Guid ActorUserId, DateTime At, Guid? LeaveRequestId = null);
