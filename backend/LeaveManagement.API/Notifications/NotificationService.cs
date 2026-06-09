using LeaveManagement.API.Data;
using LeaveManagement.API.Notifications.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.API.Notifications;

public sealed class NotificationService(LeaveManagementDbContext dbContext)
{
    public async Task<IReadOnlyList<NotificationResponse>> ListOwnAsync(Guid userId, CancellationToken cancellationToken)
    {
        return await dbContext.Notifications
            .Where(notification => notification.UserId == userId)
            .OrderBy(notification => notification.IsRead)
            .ThenByDescending(notification => notification.CreatedAt)
            .Select(notification => new NotificationResponse(
                notification.Id,
                notification.Message,
                notification.Type.ToString(),
                notification.IsRead,
                notification.CreatedAt,
                notification.LeaveRequestId))
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> MarkReadAsync(Guid notificationId, Guid userId, CancellationToken cancellationToken)
    {
        var notification = await dbContext.Notifications.SingleOrDefaultAsync(
            notification => notification.Id == notificationId && notification.UserId == userId,
            cancellationToken);

        if (notification is null)
        {
            return false;
        }

        notification.IsRead = true;
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task MarkAllReadAsync(Guid userId, CancellationToken cancellationToken)
    {
        var notifications = await dbContext.Notifications
            .Where(notification => notification.UserId == userId && !notification.IsRead)
            .ToListAsync(cancellationToken);

        foreach (var notification in notifications)
        {
            notification.IsRead = true;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
