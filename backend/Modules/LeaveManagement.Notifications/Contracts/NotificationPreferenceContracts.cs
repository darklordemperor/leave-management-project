namespace LeaveManagement.Notifications.Contracts;

/// <summary>Per-user notification delivery preferences.</summary>
/// <param name="EmailEnabled">Whether notifications are also sent as email.</param>
/// <param name="EmailAddress">Where emails go.</param>
/// <param name="Language">en or th.</param>
/// <param name="EmailConfirmed">Password reset links only go to a confirmed address.</param>
public sealed record NotificationPreferenceResponse(
    bool EmailEnabled,
    string? EmailAddress,
    string Language = "en",
    bool EmailConfirmed = false);

/// <param name="Code">The six digits from the email.</param>
public sealed record ConfirmEmailRequest(string? Code);

/// <summary>Request to update a user's notification delivery preferences.</summary>
/// <param name="EmailEnabled">Whether notifications are also sent as email.</param>
/// <param name="EmailAddress">Also gets password reset links once it is confirmed. Another address than before gets a code.</param>
/// <param name="Language">en or th.</param>
/// <param name="CurrentPassword">Needed when the email address changes.</param>
public sealed record UpdateNotificationPreferenceRequest(
    bool EmailEnabled,
    string? EmailAddress,
    string? Language = null,
    string? CurrentPassword = null);
