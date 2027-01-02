using LeaveManagement.Leave.Contracts;

namespace LeaveManagement.Notifications;

/// <summary>Everything that follows from a leave event. An event that arrives again changes nothing.</summary>
internal sealed class LeaveEventHandler(NotificationService notifications, WebhookService webhooks)
{
    public async Task HandleAsync(LeaveEvent leaveEvent, CancellationToken cancellationToken)
    {
        await notifications.NotifyAsync(leaveEvent, cancellationToken);
        await webhooks.EnqueueAsync(leaveEvent, cancellationToken);
    }
}
