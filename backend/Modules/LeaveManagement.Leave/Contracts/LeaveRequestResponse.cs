namespace LeaveManagement.Leave.Contracts;

/// <summary>
/// Leave request returned by leave request endpoints.
/// </summary>
/// <param name="Id">Leave request identifier.</param>
/// <param name="EmployeeId">User identifier of the employee who owns the request.</param>
/// <param name="EmployeeName">First and last name of that employee.</param>
/// <param name="LeaveType">Leave type label.</param>
/// <param name="StartDate">First leave date.</param>
/// <param name="EndDate">Last leave date.</param>
/// <param name="Days">Days the request costs: Monday to Friday, or with weekends for requests from before this rule.</param>
/// <param name="Reason">Employee-provided reason.</param>
/// <param name="Status">Current state-machine status.</param>
/// <param name="RejectionReason">Manager-provided rejection reason when rejected.</param>
/// <param name="CreatedAt">UTC creation timestamp.</param>
/// <param name="UpdatedAt">UTC last update timestamp.</param>
/// <param name="ExpiresAt">UTC timestamp when a pending request expires.</param>
/// <param name="Version">Changes with every update. Send it back to make sure that nobody changed the request meanwhile.</param>
/// <param name="HalfDay">Full, or the half of the day.</param>
/// <param name="AttachmentCount">Number of attached files.</param>
/// <param name="AttachmentRequired">Whether the leave policy wants a file before the request can be approved.</param>
/// <param name="CancellationRequestedAt">UTC timestamp of the employee asking to cancel the approved leave, until the manager decides.</param>
/// <param name="CancellationReason">Why the employee wants to cancel it.</param>
/// <param name="RecordedByHr">Whether HR entered the leave for the employee, and can cancel it again.</param>
/// <param name="ManagerApprovedAt">UTC timestamp of the manager approving long leave, until HR approves it too.</param>
/// <param name="CommentCount">Number of comments.</param>
public sealed record LeaveRequestResponse(
    Guid Id,
    Guid EmployeeId,
    string EmployeeName,
    string LeaveType,
    DateOnly StartDate,
    DateOnly EndDate,
    decimal Days,
    string Reason,
    string Status,
    string? RejectionReason,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    DateTime ExpiresAt,
    uint Version,
    string HalfDay = "Full",
    int AttachmentCount = 0,
    bool AttachmentRequired = false,
    DateTime? CancellationRequestedAt = null,
    string? CancellationReason = null,
    bool RecordedByHr = false,
    DateTime? ManagerApprovedAt = null,
    int CommentCount = 0);
