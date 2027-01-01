namespace LeaveManagement.Leave.Contracts;

/// <summary>Overtime for which an employee wants time off.</summary>
/// <param name="Id">Identifier of the request.</param>
/// <param name="EmployeeId">Who worked.</param>
/// <param name="EmployeeName">First and last name.</param>
/// <param name="WorkedOn">The day of the overtime.</param>
/// <param name="Days">0.5 or 1 day off.</param>
/// <param name="Reason">What the work was.</param>
/// <param name="Status">Pending, Approved, Rejected, or Cancelled.</param>
/// <param name="RejectionReason">Why it was rejected.</param>
/// <param name="ExpiresOn">The last day on which the time off can be taken, when approved.</param>
/// <param name="CreatedAt">UTC time of the request.</param>
public sealed record OvertimeResponse(
    Guid Id,
    Guid EmployeeId,
    string EmployeeName,
    DateOnly WorkedOn,
    decimal Days,
    string Reason,
    string Status,
    string? RejectionReason,
    DateOnly? ExpiresOn,
    DateTime CreatedAt);

/// <summary>Request for time off for overtime.</summary>
public sealed record CreateOvertimeRequest(DateOnly WorkedOn, decimal Days, string Reason);

/// <summary>Time off for overtime that can still be taken.</summary>
/// <param name="DaysLeft">All of it.</param>
/// <param name="Expiring">What is left by the last day on which it can be taken, the next one first.</param>
public sealed record CompensatoryBalanceResponse(decimal DaysLeft, IReadOnlyList<ExpiringDays> Expiring);

/// <param name="ExpiresOn">The last day.</param>
/// <param name="Days">Days off.</param>
public sealed record ExpiringDays(DateOnly ExpiresOn, decimal Days);
