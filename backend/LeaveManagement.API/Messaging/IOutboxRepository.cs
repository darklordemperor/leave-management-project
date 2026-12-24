using LeaveManagement.API.Domain.Entities;

namespace LeaveManagement.API.Messaging;

public sealed record OutboxBacklog(int Count, DateTime? OldestCreatedAt);

public interface IOutboxRepository
{
    /// <summary>Saved with the other changes of the transaction, so an event exists exactly when its change does.</summary>
    void Add(LeaveEvent leaveEvent);

    /// <summary>Events that Kafka does not have yet.</summary>
    Task<OutboxBacklog> GetBacklogAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Only one instance of the API publishes at a time, or events could overtake each other. Holds until the transaction
    /// ends. False when another instance is publishing.
    /// </summary>
    Task<bool> TryLockForPublishingAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<OutboxEvent>> ListUnpublishedAsync(int limit, CancellationToken cancellationToken);

    Task MarkPublishedAsync(IReadOnlyCollection<long> sequences, DateTime now, CancellationToken cancellationToken);

    Task<int> DeletePublishedBeforeAsync(DateTime before, CancellationToken cancellationToken);
}
