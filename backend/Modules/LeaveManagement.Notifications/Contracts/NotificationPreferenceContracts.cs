namespace LeaveManagement.Notifications.Contracts;

/// <summary>Per-user notification delivery preferences.</summary>
public sealed record NotificationPreferenceResponse(bool EmailEnabled, string? EmailAddress);

/// <summary>Request to update a user's notification delivery preferences.</summary>
public sealed record UpdateNotificationPreferenceRequest(bool EmailEnabled, string? EmailAddress);
