namespace LeaveManagement.Notifications.Contracts;

/// <summary>Per-user notification delivery preferences.</summary>
public sealed record NotificationPreferenceResponse(bool EmailEnabled, string? EmailAddress, string Language = "en");

/// <summary>Request to update a user's notification delivery preferences.</summary>
/// <param name="EmailEnabled">Whether notifications are also sent as email.</param>
/// <param name="EmailAddress">Also gets password reset links.</param>
/// <param name="Language">en or th.</param>
/// <param name="CurrentPassword">Needed when the email address changes.</param>
public sealed record UpdateNotificationPreferenceRequest(
    bool EmailEnabled,
    string? EmailAddress,
    string? Language = null,
    string? CurrentPassword = null);
