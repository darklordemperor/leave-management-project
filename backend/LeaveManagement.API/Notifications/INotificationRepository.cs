using LeaveManagement.API.Domain.Entities;

namespace LeaveManagement.API.Notifications;

public interface INotificationRepository
{
    Task<IReadOnlyList<Notification>> ListByUserAsync(Guid userId, CancellationToken cancellationToken);

    Task<Notification?> FindByIdAndUserAsync(Guid notificationId, Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Notification>> ListUnreadByUserAsync(Guid userId, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
