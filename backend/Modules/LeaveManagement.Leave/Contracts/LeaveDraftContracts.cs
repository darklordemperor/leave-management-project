namespace LeaveManagement.Leave.Contracts;

/// <summary>Everything can be missing.</summary>
/// <param name="LeaveType">Name of a leave type.</param>
/// <param name="StartDate">First day.</param>
/// <param name="EndDate">Last day.</param>
/// <param name="HalfDay">Full, Morning, or Afternoon.</param>
/// <param name="Reason">At most 1000 characters.</param>
public sealed record SaveLeaveDraftRequest(
    string? LeaveType = null,
    DateOnly? StartDate = null,
    DateOnly? EndDate = null,
    string? HalfDay = null,
    string? Reason = null);

public sealed record LeaveDraftResponse(
    Guid Id,
    string? LeaveType,
    DateOnly? StartDate,
    DateOnly? EndDate,
    string HalfDay,
    string Reason,
    DateTime UpdatedAt);
