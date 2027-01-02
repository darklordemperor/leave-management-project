namespace LeaveManagement.Notifications.Contracts;

/// <summary>A leave event that did not become a notification.</summary>
/// <param name="Id">For trying it again.</param>
/// <param name="Type">What happened, or null when the message cannot be read.</param>
/// <param name="StartDate">First day of the leave.</param>
/// <param name="EndDate">Last day of the leave.</param>
/// <param name="Error">Why it failed the last time.</param>
/// <param name="FailedAt">When it failed the last time.</param>
public sealed record DeadLetterResponse(
    Guid Id,
    string? Type,
    DateOnly? StartDate,
    DateOnly? EndDate,
    string Error,
    DateTime FailedAt);
