using LeaveManagement.Notifications.Domain;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Notifications;

internal interface INotificationRepository
{
    /// <summary>One entry more than the limit when there is a next page.</summary>
    Task<IReadOnlyList<Notification>> ListByUserAsync(Guid userId, PageRequest page, CancellationToken cancellationToken);

    /// <summary>Returns false when there already is one with this id.</summary>
    Task<bool> AddOnceAsync(Notification notification, CancellationToken cancellationToken);

    Task<int> CountUnreadAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Returns false when the user has no such notification.</summary>
    Task<bool> MarkReadAsync(Guid notificationId, Guid userId, CancellationToken cancellationToken);

    Task MarkAllReadAsync(Guid userId, CancellationToken cancellationToken);

    Task<NotificationPreference?> GetPreferenceAsync(Guid userId, CancellationToken cancellationToken);

    Task SavePreferenceAsync(NotificationPreference preference, CancellationToken cancellationToken);
}
