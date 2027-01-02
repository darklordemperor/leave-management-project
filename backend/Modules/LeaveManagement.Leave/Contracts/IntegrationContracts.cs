namespace LeaveManagement.Leave.Contracts;

/// <summary>Leave for another system. Without reasons and comments, which are private.</summary>
/// <param name="Id">The leave. It keeps this id when it changes.</param>
/// <param name="EmployeeId">Who is away.</param>
/// <param name="EmployeeUsername">Their name in the app.</param>
/// <param name="LeaveType">Name of the leave type.</param>
/// <param name="StartDate">First day.</param>
/// <param name="EndDate">Last day.</param>
/// <param name="HalfDay">Full, Morning, or Afternoon.</param>
/// <param name="Days">Working days it costs.</param>
/// <param name="Status">Approved, or Cancelled, also for requests that nobody approved.</param>
/// <param name="UpdatedAt">When it changed last.</param>
public sealed record IntegrationLeaveResponse(
    Guid Id,
    Guid EmployeeId,
    string? EmployeeUsername,
    string LeaveType,
    DateOnly StartDate,
    DateOnly EndDate,
    string HalfDay,
    decimal Days,
    string Status,
    DateTime UpdatedAt);
