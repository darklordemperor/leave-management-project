namespace LeaveManagement.Leave.Contracts;

/// <summary>
/// Request body for creating a leave request.
/// </summary>
/// <param name="LeaveType">Name of an active leave type, such as Annual, Sick, or Personal.</param>
/// <param name="StartDate">First leave date.</param>
/// <param name="EndDate">Last leave date.</param>
/// <param name="Reason">Employee-provided reason for the request. At most 1000 characters.</param>
/// <param name="HalfDay">Morning or Afternoon for half of a single day.</param>
/// <param name="EmployeeId">Who is away, only when HR enters the leave for somebody. It is approved at once then.</param>
public sealed record CreateLeaveRequestRequest(
    string LeaveType,
    DateOnly StartDate,
    DateOnly EndDate,
    string Reason,
    string? HalfDay = null,
    Guid? EmployeeId = null);
