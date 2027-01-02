using LeaveManagement.Notifications.Domain;

namespace LeaveManagement.Notifications;

internal interface IPushSubscriptionRepository
{
    Task<IReadOnlyList<PushSubscription>> ListAsync(Guid userId, CancellationToken cancellationToken);

    Task<PushSubscription?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// A browser belongs to whoever turned it on last. Only the newest <see cref="PushSubscription.MaxPerUser"/> stay.
    /// </summary>
    Task SaveAsync(PushSubscription subscription, CancellationToken cancellationToken);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken);

    Task DeleteAsync(Guid userId, string endpoint, CancellationToken cancellationToken);
}
