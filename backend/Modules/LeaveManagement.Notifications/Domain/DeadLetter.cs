namespace LeaveManagement.Notifications.Domain;

/// <summary>A leave event that could not be handled, until HR tries it again or gives it up.</summary>
internal sealed class DeadLetter
{
    public const int MaxErrorLength = 500;

    /// <summary>The id of the event, or one made of its text when that cannot be read. So it is only here once.</summary>
    public Guid Id { get; set; }

    /// <summary>The message from Kafka, which does not have to be JSON.</summary>
    public string Payload { get; set; } = string.Empty;

    public string Error { get; set; } = string.Empty;
    public DateTime FailedAt { get; set; }
}
