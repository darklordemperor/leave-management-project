namespace LeaveManagement.Notifications.Domain;

internal sealed class NotificationPreference
{
    public const int MaxEmailLength = 254;

    public Guid UserId { get; set; }
    public bool EmailEnabled { get; set; }
    public string? EmailAddress { get; set; }
    public DateTime UpdatedAt { get; set; }
}
