using LeaveManagement.API.Data;
using LeaveManagement.API.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.API.Notifications;

public sealed class NotificationRepository(LeaveManagementDbContext dbContext) : INotificationRepository
{
    public async Task<IReadOnlyList<Notification>> ListByUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        return await dbContext.Notifications
            .Where(notification => notification.UserId == userId)
            .OrderBy(notification => notification.IsRead)
            .ThenByDescending(notification => notification.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public Task<Notification?> FindByIdAndUserAsync(Guid notificationId, Guid userId, CancellationToken cancellationToken)
    {
        return dbContext.Notifications.SingleOrDefaultAsync(
            notification => notification.Id == notificationId && notification.UserId == userId,
            cancellationToken);
    }

    public async Task<IReadOnlyList<Notification>> ListUnreadByUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        return await dbContext.Notifications
            .Where(notification => notification.UserId == userId && !notification.IsRead)
            .ToListAsync(cancellationToken);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        return dbContext.SaveChangesAsync(cancellationToken);
    }
}
