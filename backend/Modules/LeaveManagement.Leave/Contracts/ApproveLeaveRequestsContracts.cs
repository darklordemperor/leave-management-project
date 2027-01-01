namespace LeaveManagement.Leave.Contracts;

/// <param name="Id">The leave request.</param>
/// <param name="Version">The version the manager looked at, so that nobody approves what the employee changed meanwhile.</param>
public sealed record ApproveLeaveRequest(Guid Id, uint Version);

/// <summary>Request to approve several leave requests at once.</summary>
/// <param name="Requests">1 to 100 of them.</param>
public sealed record ApproveLeaveRequestsRequest(IReadOnlyList<ApproveLeaveRequest> Requests)
{
    public const int MaxRequests = 100;
}

/// <param name="Id">The leave request.</param>
/// <param name="Approved">Whether it is approved now.</param>
/// <param name="Message">Why not.</param>
/// <param name="Code">The same as the single approval has.</param>
public sealed record ApproveLeaveRequestResult(Guid Id, bool Approved, string? Message, string? Code);
