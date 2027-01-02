namespace LeaveManagement.Leave.Domain;

/// <summary>A request that is not ready to be sent. Only the employee sees it, and it takes no days.</summary>
internal sealed class LeaveDraft
{
    public const int MaxPerEmployee = 10;

    public Guid Id { get; set; }
    public Guid EmployeeId { get; set; }

    /// <summary>Not checked before the request is sent: HR may have removed the type by then.</summary>
    public string? LeaveType { get; set; }

    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public Contracts.HalfDayPart HalfDay { get; set; }
    public string Reason { get; set; } = string.Empty;
    public DateTime UpdatedAt { get; set; }
}
