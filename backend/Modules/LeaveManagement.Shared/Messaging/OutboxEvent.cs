namespace LeaveManagement.Shared.Messaging;

/// <summary>An event that was saved together with the change it tells about, and then goes to Kafka.</summary>
internal sealed class OutboxEvent
{
    /// <summary>The order of events with the same key.</summary>
    public long Sequence { get; set; }

    public Guid EventId { get; set; }
    public string Topic { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public string Key { get; set; } = string.Empty;
    public string Payload { get; set; } = string.Empty;

    /// <summary>The trace of the request that caused the event.</summary>
    public string? TraceParent { get; set; }

    public DateTime CreatedAt { get; set; }

    /// <summary>Null until Kafka has the event.</summary>
    public DateTime? PublishedAt { get; set; }
}
