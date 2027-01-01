namespace LeaveManagement.Leave.Contracts;

/// <summary>
/// Request body for changing a pending leave request.
/// </summary>
/// <param name="LeaveType">Name of an active leave type, such as Annual, Sick, or Personal.</param>
/// <param name="StartDate">First leave date.</param>
/// <param name="EndDate">Last leave date.</param>
/// <param name="Reason">Employee-provided reason for the request. At most 1000 characters.</param>
/// <param name="Version">Version of the request that the employee looked at. An older one returns 409.</param>
public sealed record UpdateLeaveRequestRequest(
    string LeaveType,
    DateOnly StartDate,
    DateOnly EndDate,
    string Reason,
    uint Version,
    string? HalfDay = null);
