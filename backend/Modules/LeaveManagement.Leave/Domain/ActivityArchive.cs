namespace LeaveManagement.Leave.Domain;

/// <summary>A month of the activity log in a file of the attachment storage.</summary>
internal sealed class ActivityArchive
{
    public Guid Id { get; set; }

    /// <summary>First day of the month.</summary>
    public DateOnly Month { get; set; }

    public int Entries { get; set; }
    public string StorageKey { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}
