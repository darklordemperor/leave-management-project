namespace LeaveManagement.API.LeaveRequests.Contracts;

public sealed record LeaveRequestResponse(
    Guid Id,
    Guid EmployeeId,
    string LeaveType,
    DateOnly StartDate,
    DateOnly EndDate,
    string Reason,
    string Status,
    string? RejectionReason,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    DateTime ExpiresAt);
