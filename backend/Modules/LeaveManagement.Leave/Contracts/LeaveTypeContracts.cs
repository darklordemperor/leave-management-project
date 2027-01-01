namespace LeaveManagement.Leave.Contracts;

/// <summary>A type of leave and its rules.</summary>
/// <param name="Name">English name, which requests, events, and reports use. It never changes.</param>
/// <param name="ThaiName">Thai name.</param>
/// <param name="DefaultDays">Days for new employees and after a yearly rollover, or null when the type has no balance.</param>
/// <param name="MinNoticeDays">Days between the request and the first day. 0 means none.</param>
/// <param name="AttachmentThresholdDays">Leave of this many days or more needs a file. 0 means never.</param>
/// <param name="CountsForTeamLimit">Whether it takes a place of the team limit.</param>
/// <param name="IsActive">Whether employees can ask for it.</param>
/// <param name="BuiltIn">Annual, Sick, and Personal. Their rules are in the leave policy.</param>
public sealed record LeaveTypeResponse(
    string Name,
    string ThaiName,
    decimal? DefaultDays,
    int MinNoticeDays,
    decimal AttachmentThresholdDays,
    bool CountsForTeamLimit,
    bool IsActive,
    bool BuiltIn);

/// <summary>A new type of leave. Every employee gets the default days at once.</summary>
public sealed record CreateLeaveTypeRequest(
    string Name,
    string ThaiName,
    decimal? DefaultDays,
    int MinNoticeDays,
    decimal AttachmentThresholdDays,
    bool CountsForTeamLimit);

/// <summary>New rules of a type of leave. Balances stay as they are.</summary>
public sealed record UpdateLeaveTypeRequest(
    string ThaiName,
    decimal? DefaultDays,
    int MinNoticeDays,
    decimal AttachmentThresholdDays,
    bool CountsForTeamLimit,
    bool IsActive);
