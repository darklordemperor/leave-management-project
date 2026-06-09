namespace LeaveManagement.API.LeaveRequests.Contracts;

/// <summary>
/// Request body for creating a leave request.
/// </summary>
/// <param name="LeaveType">Leave type. Allowed values are Annual, Sick, and Personal.</param>
/// <param name="StartDate">First leave date.</param>
/// <param name="EndDate">Last leave date.</param>
/// <param name="Reason">Employee-provided reason for the request.</param>
public sealed record CreateLeaveRequestRequest(
    string LeaveType,
    DateOnly StartDate,
    DateOnly EndDate,
    string Reason);
