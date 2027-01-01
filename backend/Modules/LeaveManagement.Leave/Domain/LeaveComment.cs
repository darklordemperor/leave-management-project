namespace LeaveManagement.Leave.Domain;

/// <summary>A message about a leave request, between the employee and who decides.</summary>
internal sealed class LeaveComment
{
    public const int MaxTextLength = 1000;

    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid LeaveRequestId { get; init; }
    public Guid AuthorUserId { get; init; }
    public required string Text { get; init; }
    public DateTime CreatedAt { get; init; }
}
