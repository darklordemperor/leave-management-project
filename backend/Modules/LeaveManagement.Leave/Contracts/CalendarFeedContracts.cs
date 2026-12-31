namespace LeaveManagement.Leave.Contracts;

/// <summary>Personal iCal (.ics) subscription token and path.</summary>
public sealed record CalendarFeedTokenResponse(string Token, string FeedPath);
