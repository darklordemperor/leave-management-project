namespace LeaveManagement.Leave.Domain;

/// <summary>Days on which HR wants everybody at work, such as the end of the year. Sick leave is always possible.</summary>
internal sealed class BlockedPeriod
{
    public const int MaxReasonLength = 150;

    public Guid Id { get; init; } = Guid.NewGuid();
    public DateOnly StartDate { get; init; }
    public DateOnly EndDate { get; init; }

    /// <summary>The name of a department, or null for everybody.</summary>
    public string? Department { get; set; }

    public required string Reason { get; init; }
    public DateTime CreatedAt { get; init; }
}
