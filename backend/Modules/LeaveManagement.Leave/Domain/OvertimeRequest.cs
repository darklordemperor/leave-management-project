namespace LeaveManagement.Leave.Domain;

internal enum OvertimeStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2,
    Cancelled = 3
}

/// <summary>Work on a free day or in the evening, for which the employee wants time off instead.</summary>
internal sealed class OvertimeRequest
{
    public const decimal MaxDays = 1m;

    /// <summary>How long afterwards it can be asked for.</summary>
    public const int MaxAgeDays = 90;

    public Guid Id { get; init; }
    public Guid EmployeeId { get; init; }
    public DateOnly WorkedOn { get; init; }

    /// <summary>Half a day or a day.</summary>
    public decimal Days { get; init; }

    public required string Reason { get; init; }
    public OvertimeStatus Status { get; set; } = OvertimeStatus.Pending;
    public string? RejectionReason { get; set; }

    /// <summary>The last day on which the time off can be taken. Set with the approval, so a slow answer costs nothing.</summary>
    public DateOnly? ExpiresOn { get; set; }

    public DateTime CreatedAt { get; init; }
    public DateTime UpdatedAt { get; set; }
}
