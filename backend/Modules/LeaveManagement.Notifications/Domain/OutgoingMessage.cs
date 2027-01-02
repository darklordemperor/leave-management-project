namespace LeaveManagement.Notifications.Domain;

internal enum OutgoingChannel
{
    Email = 0,
    Push = 1
}

/// <summary>An email or a push message that did not go out yet. The row is deleted once it did.</summary>
internal sealed class OutgoingMessage
{
    public Guid Id { get; set; }
    public OutgoingChannel Channel { get; set; }

    /// <summary>Encrypted, because a password reset link lets whoever reads it into the account.</summary>
    public string EncryptedContent { get; set; } = string.Empty;

    public int Attempts { get; set; }
    public DateTime NextAttemptAt { get; set; }

    /// <summary>When nobody needs it any more, such as a link that does not work then.</summary>
    public DateTime ExpiresAt { get; set; }

    public DateTime CreatedAt { get; set; }
}
