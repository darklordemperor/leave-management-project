namespace LeaveManagement.Notifications.Domain;

/// <summary>One email about the open requests and the leave of a team.</summary>
internal enum SummaryEmail
{
    Off = 0,
    Daily = 1,
    Weekly = 2
}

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
    public SummaryEmail SummaryEmail { get; set; }

    /// <summary>The day of the last one, or when it was turned on.</summary>
    public DateOnly? LastSummaryOn { get; set; }

    public DateTime UpdatedAt { get; set; }
}
