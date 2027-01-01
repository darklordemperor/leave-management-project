namespace LeaveManagement.Notifications.Domain;

internal sealed class NotificationPreference
{
    public const int MaxEmailLength = 254;
    public const int MaxLanguageLength = 10;

    public Guid UserId { get; set; }
    public bool EmailEnabled { get; set; }
    public string? EmailAddress { get; set; }
    public string Language { get; set; } = "en";

    /// <summary>When the user showed that they get the emails of this address. Null again for another address.</summary>
    public DateTime? EmailConfirmedAt { get; set; }

    public string? EmailCodeHash { get; set; }
    public DateTime? EmailCodeSentAt { get; set; }
    public int EmailCodeAttempts { get; set; }
    public DateTime UpdatedAt { get; set; }
}
