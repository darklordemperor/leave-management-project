namespace LeaveManagement.Leave.Domain;

internal sealed class LeaveAttachment
{
    public const long MaxSizeBytes = 5 * 1024 * 1024; // 5 MB

    public Guid Id { get; set; }
    public Guid LeaveRequestId { get; set; }
    public Guid UploadedByUserId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public string StorageKey { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}
