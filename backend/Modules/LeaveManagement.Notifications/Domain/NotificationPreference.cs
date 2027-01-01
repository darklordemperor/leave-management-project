namespace LeaveManagement.Notifications.Domain;

internal sealed class NotificationPreference
{
    public const int MaxEmailLength = 254;
    public const int MaxLanguageLength = 10;

    public Guid UserId { get; set; }
    public bool EmailEnabled { get; set; }
    public string? EmailAddress { get; set; }
    public string Language { get; set; } = "en";
    public DateTime UpdatedAt { get; set; }
}
