using LeaveManagement.Leave.Contracts;

namespace LeaveManagement.Leave.Domain;

internal sealed class LeaveRequest
{
    /// <summary>For the reason of the employee and the one of the manager.</summary>
    public const int MaxReasonLength = 1000;

    public Guid Id { get; set; }
    public Guid EmployeeId { get; set; }
    public LeaveType LeaveType { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public string Reason { get; set; } = string.Empty;
    public LeaveRequestStatus Status { get; set; } = LeaveRequestStatus.Pending;
    public string IdempotencyKey { get; set; } = string.Empty;
    public string? RejectionReason { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    /// <summary>Changes with every update of the row, because PostgreSQL maintains it (xmin).</summary>
    public uint Version { get; set; }

    /// <summary>
    /// What the request took from the balance, and what it gives back. Saved, because older requests also paid for weekends.
    /// </summary>
    public required int Days { get; set; }

    public ICollection<ActivityLog> ActivityLogs { get; set; } = [];

    /// <summary>Monday to Friday. A period can be thousands of years long, so this only looks at the days after the last whole week.</summary>
    public static int CountWorkingDays(DateOnly startDate, DateOnly endDate)
    {
        var (weeks, daysLeft) = Math.DivRem(endDate.DayNumber - startDate.DayNumber + 1, 7);
        return weeks * 5 + Enumerable.Range(0, daysLeft)
            .Count(day => IsWorkingDay(startDate.AddDays(day)));
    }

    public static bool IsWorkingDay(DateOnly day) => day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
}
