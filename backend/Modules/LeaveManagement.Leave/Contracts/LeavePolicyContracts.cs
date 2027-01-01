namespace LeaveManagement.Leave.Contracts;

/// <summary>Configurable organization-wide leave policy.</summary>
public sealed record LeavePolicyResponse(
    decimal DefaultAnnualDays,
    decimal DefaultSickDays,
    int AnnualMinNoticeDays,
    decimal SickAttachmentThresholdDays,
    DateTime UpdatedAt,
    bool ProrateFirstYear = true);

/// <summary>Request to update organization-wide leave policy. Without ProrateFirstYear that rule stays as it is.</summary>
public sealed record UpdateLeavePolicyRequest(
    decimal DefaultAnnualDays,
    decimal DefaultSickDays,
    int AnnualMinNoticeDays,
    decimal SickAttachmentThresholdDays,
    bool? ProrateFirstYear = null);
