namespace LeaveManagement.Leave.Contracts;

/// <summary>Configurable organization-wide leave policy.</summary>
public sealed record LeavePolicyResponse(
    decimal DefaultAnnualDays,
    decimal DefaultSickDays,
    int AnnualMinNoticeDays,
    decimal SickAttachmentThresholdDays,
    DateTime UpdatedAt);

/// <summary>Request to update organization-wide leave policy.</summary>
public sealed record UpdateLeavePolicyRequest(
    decimal DefaultAnnualDays,
    decimal DefaultSickDays,
    int AnnualMinNoticeDays,
    decimal SickAttachmentThresholdDays);
