namespace LeaveManagement.Notifications.Domain;

/// <summary>Another system that wants to know about approved leave.</summary>
internal sealed class Webhook
{
    public const int MaxNameLength = 100;
    public const int MaxUrlLength = 500;
    public const int MaxCount = 10;

    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;

    /// <summary>Signs the messages. Encrypted, because whoever has it can send messages that look like ours.</summary>
    public string EncryptedSecret { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }
}

/// <summary>A message for one webhook.</summary>
internal sealed class WebhookDelivery
{
    public const int MaxErrorLength = 200;

    public Guid Id { get; set; }
    public Guid WebhookId { get; set; }

    /// <summary>The leave event, so that one that arrives again is not sent twice.</summary>
    public Guid EventId { get; set; }

    public string Type { get; set; } = string.Empty;

    /// <summary>Exactly what is sent, because the signature is about every character.</summary>
    public string Body { get; set; } = string.Empty;

    public int Attempts { get; set; }

    /// <summary>Null when it arrived, or after the last attempt.</summary>
    public DateTime? NextAttemptAt { get; set; }

    public DateTime? DeliveredAt { get; set; }
    public string? LastError { get; set; }
    public DateTime CreatedAt { get; set; }
}
