namespace LeaveManagement.Leave.Contracts;

/// <summary>Metadata for a file attached to a leave request.</summary>
public sealed record LeaveAttachmentResponse(
    Guid Id,
    Guid LeaveRequestId,
    string FileName,
    string ContentType,
    long SizeBytes,
    DateTime CreatedAt);

/// <summary>Request for a manager to delegate approval authority for a date window.</summary>
public sealed record CreateDelegationRequest(
    string DelegateUsername,
    DateOnly StartDate,
    DateOnly EndDate);

/// <summary>Active or scheduled manager approval delegation.</summary>
public sealed record ManagerDelegationResponse(
    Guid Id,
    Guid ManagerId,
    Guid DelegateManagerId,
    string DelegateUsername,
    DateOnly StartDate,
    DateOnly EndDate,
    DateTime CreatedAt);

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

/// <summary>Personal iCal (.ics) subscription token and path.</summary>
public sealed record CalendarFeedTokenResponse(string Token, string FeedPath);

public sealed record MonthlyLeaveStat(int Month, int Requests, decimal TotalDays);
public sealed record DepartmentLeaveStat(string Department, int Requests, decimal TotalDays);
public sealed record LeaveTypeStat(string LeaveType, int Requests, decimal TotalDays);

/// <summary>Yearly leave analytics summary for HR and leadership dashboards.</summary>
public sealed record AnalyticsSummaryResponse(
    int Year,
    int TotalRequests,
    int ApprovedRequests,
    int RejectedRequests,
    int PendingRequests,
    double AverageApprovalHours,
    IReadOnlyList<MonthlyLeaveStat> ByMonth,
    IReadOnlyList<DepartmentLeaveStat> ByDepartment,
    IReadOnlyList<LeaveTypeStat> ByType);
