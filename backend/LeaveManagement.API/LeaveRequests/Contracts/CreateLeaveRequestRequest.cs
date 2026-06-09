namespace LeaveManagement.API.LeaveRequests.Contracts;

public sealed record CreateLeaveRequestRequest(
    string LeaveType,
    DateOnly StartDate,
    DateOnly EndDate,
    string Reason);
