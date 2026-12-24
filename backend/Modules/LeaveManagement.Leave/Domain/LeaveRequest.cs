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

    public int Days => CountDays(StartDate, EndDate);

    public ICollection<ActivityLog> ActivityLogs { get; set; } = [];

    public static int CountDays(DateOnly startDate, DateOnly endDate)
    {
        return endDate.DayNumber - startDate.DayNumber + 1;
    }
}
