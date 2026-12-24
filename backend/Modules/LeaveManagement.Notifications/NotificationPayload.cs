using LeaveManagement.Notifications.Domain;

namespace LeaveManagement.Notifications;

internal sealed record NotificationPayload(
    Guid Id,
    string Message,
    string Type,
    bool IsRead,
    DateTime CreatedAt,
    Guid? LeaveRequestId)
{
    public static NotificationPayload FromEntity(Notification notification)
    {
        return new NotificationPayload(
            notification.Id,
            notification.Message,
            notification.Type.ToString(),
            notification.IsRead,
            notification.CreatedAt,
            notification.LeaveRequestId);
    }
}
