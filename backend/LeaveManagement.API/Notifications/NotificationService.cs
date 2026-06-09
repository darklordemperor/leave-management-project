using LeaveManagement.API.Notifications.Contracts;

namespace LeaveManagement.API.Notifications;

public sealed class NotificationService(INotificationRepository repository)
{
    public async Task<IReadOnlyList<NotificationResponse>> ListOwnAsync(Guid userId, CancellationToken cancellationToken)
    {
        var notifications = await repository.ListByUserAsync(userId, cancellationToken);

        return notifications
            .Select(notification => new NotificationResponse(
                notification.Id,
                notification.Message,
                notification.Type.ToString(),
                notification.IsRead,
                notification.CreatedAt,
                notification.LeaveRequestId))
            .ToList();
    }

    public async Task<bool> MarkReadAsync(Guid notificationId, Guid userId, CancellationToken cancellationToken)
    {
        var notification = await repository.FindByIdAndUserAsync(notificationId, userId, cancellationToken);

        if (notification is null)
        {
            return false;
        }

        notification.IsRead = true;
        await repository.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task MarkAllReadAsync(Guid userId, CancellationToken cancellationToken)
    {
        var notifications = await repository.ListUnreadByUserAsync(userId, cancellationToken);

        foreach (var notification in notifications)
        {
            notification.IsRead = true;
        }

        await repository.SaveChangesAsync(cancellationToken);
    }
}
