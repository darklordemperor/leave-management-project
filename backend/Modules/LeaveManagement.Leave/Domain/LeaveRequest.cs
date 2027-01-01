using LeaveManagement.Leave.Contracts;

namespace LeaveManagement.Leave.Domain;

internal sealed class LeaveRequest
{
    /// <summary>For the reason of the employee and the one of the manager.</summary>
    public const int MaxReasonLength = 1000;

    public Guid Id { get; set; }
    public Guid EmployeeId { get; set; }
    /// <summary>The name of a <see cref="LeaveTypeDefinition"/>.</summary>
    public required string LeaveType { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public string Reason { get; set; } = string.Empty;
    public LeaveRequestStatus Status { get; set; } = LeaveRequestStatus.Pending;
    public string IdempotencyKey { get; set; } = string.Empty;
    public string? RejectionReason { get; set; }

    /// <summary>
    /// Set while an approved request waits for the manager to cancel it. It stays approved until then, so the employee
    /// counts as away.
    /// </summary>
    public DateTime? CancellationRequestedAt { get; set; }

    /// <summary>Why the employee no longer wants the leave.</summary>
    public string? CancellationReason { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    /// <summary>Changes with every update of the row, because PostgreSQL maintains it (xmin).</summary>
    public uint Version { get; set; }

    /// <summary>
    /// What the request took from the balance, and what it gives back. Saved, because older requests also paid for weekends.
    /// </summary>
    public required decimal Days { get; set; }

    /// <summary>Full day, or Morning / Afternoon for single-day half-day requests.</summary>
    public HalfDayPart HalfDay { get; set; } = HalfDayPart.Full;

    public ICollection<ActivityLog> ActivityLogs { get; set; } = [];

    /// <summary>Monday to Friday, excluding optional public holidays. Half-day requests on a working day cost 0.5 days.</summary>
    public static decimal CountWorkingDays(
        DateOnly startDate,
        DateOnly endDate,
        IReadOnlySet<DateOnly>? holidays = null,
        HalfDayPart halfDay = HalfDayPart.Full)
    {
        var (weeks, daysLeft) = Math.DivRem(endDate.DayNumber - startDate.DayNumber + 1, 7);
        var workingDays = weeks * 5 + Enumerable.Range(0, daysLeft)
            .Count(day => IsWorkingDay(startDate.AddDays(day)));

        if (holidays is not null && holidays.Count > 0)
        {
            var weekdayHolidays = holidays.Count(h => h >= startDate && h <= endDate && IsWorkingDay(h));
            workingDays = Math.Max(0, workingDays - weekdayHolidays);
        }

        if (halfDay != HalfDayPart.Full)
        {
            return workingDays > 0 ? 0.5m : 0m;
        }

        return workingDays;
    }

    public static bool IsWorkingDay(DateOnly day) => day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
}
