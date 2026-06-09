namespace LeaveManagement.API.LeaveRequests.Contracts;

/// <summary>
/// Request body for rejecting a pending leave request.
/// </summary>
/// <param name="RejectionReason">Manager rejection reason. Must be at least 10 characters.</param>
public sealed record RejectLeaveRequestRequest(string RejectionReason);
