using LeaveManagement.Notifications.Domain;

namespace LeaveManagement.Notifications;

internal interface IOutgoingMessageRepository
{
    /// <summary>Saved together with the other changes of the caller.</summary>
    void Add(OutgoingMessage message);

    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>Counts an attempt. Until the lease ends, no other instance takes the same messages.</summary>
    Task<IReadOnlyList<OutgoingMessage>> TakeDueAsync(
        DateTime now, DateTime leaseUntil, int limit, CancellationToken cancellationToken);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken);

    Task RetryAtAsync(Guid id, DateTime nextAttemptAt, CancellationToken cancellationToken);

    /// <summary>When the oldest email was written that did not go out at the first attempt, or null.</summary>
    Task<DateTime?> FindOldestDelayedEmailAsync(CancellationToken cancellationToken);
}
