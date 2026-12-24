namespace LeaveManagement.Shared.Messaging;

/// <summary>A message for a topic of Kafka.</summary>
/// <param name="Id">The same when the message arrives again, so consumers can skip it.</param>
/// <param name="Topic">Topic of Kafka.</param>
/// <param name="Type">What happened.</param>
/// <param name="Key">Messages with the same key arrive in order.</param>
/// <param name="Payload">JSON.</param>
/// <param name="CreatedAt">Time in UTC.</param>
public sealed record OutboxMessage(Guid Id, string Topic, string Type, string Key, string Payload, DateTime CreatedAt);

public interface IOutbox
{
    /// <summary>Saved with the other changes of the transaction, so a message exists exactly when its change does.</summary>
    void Add(OutboxMessage message);
}
