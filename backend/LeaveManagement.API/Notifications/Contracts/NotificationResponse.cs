namespace LeaveManagement.API.Notifications.Contracts;

public sealed record NotificationResponse(
    Guid Id,
    string Message,
    string Type,
    bool IsRead,
    DateTime CreatedAt,
    Guid? LeaveRequestId);
