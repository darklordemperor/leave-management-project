namespace LeaveManagement.Notifications.Domain;

internal enum NotificationType
{
    RequestApproved = 0,
    RequestRejected = 1,
    RequestCancelled = 2,
    RequestExpired = 3,
    PendingReminder = 4
}
