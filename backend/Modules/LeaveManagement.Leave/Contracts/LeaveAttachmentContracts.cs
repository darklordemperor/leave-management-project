namespace LeaveManagement.Leave.Contracts;

/// <summary>Metadata for a file attached to a leave request.</summary>
public sealed record LeaveAttachmentResponse(
    Guid Id,
    Guid LeaveRequestId,
    string FileName,
    string ContentType,
    long SizeBytes,
    DateTime CreatedAt);
