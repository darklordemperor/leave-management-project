namespace LeaveManagement.API.LeaveRequests.Contracts;

/// <summary>
/// Request body for rejecting a pending leave request.
/// </summary>
/// <param name="RejectionReason">Manager rejection reason. Must be at least 10 characters.</param>
/// <param name="Version">Optional version of the request that the manager looked at. An older one returns 409.</param>
public sealed record RejectLeaveRequestRequest(string RejectionReason, uint? Version = null);
