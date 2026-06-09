namespace LeaveManagement.API.Notifications.Contracts;

/// <summary>
/// Notification returned to the authenticated recipient.
/// </summary>
/// <param name="Id">Notification identifier.</param>
/// <param name="Message">Human-readable notification message.</param>
/// <param name="Type">Notification type label.</param>
/// <param name="IsRead">Whether the recipient has read the notification.</param>
/// <param name="CreatedAt">UTC creation timestamp.</param>
/// <param name="LeaveRequestId">Related leave request identifier when available.</param>
public sealed record NotificationResponse(
    Guid Id,
    string Message,
    string Type,
    bool IsRead,
    DateTime CreatedAt,
    Guid? LeaveRequestId);
