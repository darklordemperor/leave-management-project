using LeaveManagement.API.Api;
using LeaveManagement.API.Notifications.Contracts;

namespace LeaveManagement.API.Notifications;

public sealed class NotificationService(INotificationRepository repository)
{
    public async Task<NotificationPage> ListOwnAsync(Guid userId, PageRequest request, CancellationToken cancellationToken)
    {
        var notifications = await repository.ListByUserAsync(userId, request, cancellationToken);
        var page = Page<NotificationResponse>.From(
            [.. notifications.Select(notification => new NotificationResponse(
                notification.Id,
                notification.Message,
                notification.Type.ToString(),
                notification.IsRead,
                notification.CreatedAt,
                notification.LeaveRequestId))],
            request.Limit,
            notification => new PageCursor(notification.CreatedAt, notification.Id, notification.IsRead));

        return new NotificationPage(
            page.Items, page.NextCursor, await repository.CountUnreadAsync(userId, cancellationToken));
    }

    public Task<bool> MarkReadAsync(Guid notificationId, Guid userId, CancellationToken cancellationToken)
    {
        return repository.MarkReadAsync(notificationId, userId, cancellationToken);
    }

    public Task MarkAllReadAsync(Guid userId, CancellationToken cancellationToken)
    {
        return repository.MarkAllReadAsync(userId, cancellationToken);
    }
}
