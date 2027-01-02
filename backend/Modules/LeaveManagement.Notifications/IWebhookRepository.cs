using LeaveManagement.Notifications.Contracts;
using LeaveManagement.Notifications.Domain;

namespace LeaveManagement.Notifications;

internal interface IWebhookRepository
{
    Task<IReadOnlyList<WebhookResponse>> ListAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> ListIdsAsync(CancellationToken cancellationToken);

    /// <summary>Nobody else can add one until the transaction ends.</summary>
    Task<int> LockAndCountAsync(CancellationToken cancellationToken);

    Task<Webhook?> FindAsync(Guid id, CancellationToken cancellationToken);

    void Add(Webhook webhook);

    /// <summary>With its messages.</summary>
    void Remove(Webhook webhook);

    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>Does nothing when the webhook has a message about the event, or is gone.</summary>
    Task AddDeliveryOnceAsync(WebhookDelivery delivery, CancellationToken cancellationToken);

    /// <summary>
    /// Messages to send now, with one more attempt. Others do not get them until <paramref name="leaseUntil"/>, when this
    /// instance has not said by then how it went.
    /// </summary>
    Task<IReadOnlyList<WebhookDelivery>> TakeDueAsync(
        DateTime now, DateTime leaseUntil, int limit, CancellationToken cancellationToken);

    Task DeliveredAsync(Guid deliveryId, DateTime now, CancellationToken cancellationToken);

    /// <param name="deliveryId">The message.</param>
    /// <param name="error">What HR sees.</param>
    /// <param name="nextAttemptAt">Null gives up.</param>
    /// <param name="cancellationToken">Ends the query.</param>
    Task FailedAsync(Guid deliveryId, string error, DateTime? nextAttemptAt, CancellationToken cancellationToken);

    /// <summary>Messages that were given up start again from the first attempt. Returns how many.</summary>
    Task<int> RetryFailedAsync(Guid webhookId, DateTime now, CancellationToken cancellationToken);

    /// <summary>Messages that arrived or were given up.</summary>
    Task<int> DeleteFinishedBeforeAsync(DateTime createdBefore, CancellationToken cancellationToken);
}
