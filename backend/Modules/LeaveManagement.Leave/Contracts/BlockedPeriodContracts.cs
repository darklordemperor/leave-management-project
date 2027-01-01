namespace LeaveManagement.Leave.Contracts;

/// <summary>Days on which employees cannot take leave, except for types that nobody plans, such as sick leave.</summary>
/// <param name="Id">Identifier of the period.</param>
/// <param name="StartDate">First day.</param>
/// <param name="EndDate">Last day.</param>
/// <param name="Department">The department, or null for everybody.</param>
/// <param name="Reason">Why, which employees see.</param>
public sealed record BlockedPeriodResponse(Guid Id, DateOnly StartDate, DateOnly EndDate, string? Department, string Reason);

/// <summary>Request to add days without leave.</summary>
public sealed record CreateBlockedPeriodRequest(DateOnly StartDate, DateOnly EndDate, string? Department, string Reason);
