namespace LeaveManagement.Notifications.Domain;

internal enum NotificationType
{
    RequestApproved = 0,
    RequestRejected = 1,
    RequestCancelled = 2,
    RequestExpired = 3,
    PendingReminder = 4,
    CancellationRequested = 5,
    CancellationApproved = 6,
    CancellationDeclined = 7,
    LeaveRecorded = 8,
    LeaveRecordCancelled = 9,
    LeaveDaysReturned = 10,
    LeaveAfterLastDay = 11,
    CarryOverReminder = 12,
    LeaveForwardedToHr = 13,
    SecondApprovalNeeded = 14,
    CommentAdded = 15,
    OvertimeRequested = 16,
    OvertimeApproved = 17,
    OvertimeRejected = 18
}
