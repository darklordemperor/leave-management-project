namespace LeaveManagement.Shared.Messaging;

internal sealed record OutboxBacklog(int Count, DateTime? OldestCreatedAt);

internal interface IOutboxRepository : IOutbox
{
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
