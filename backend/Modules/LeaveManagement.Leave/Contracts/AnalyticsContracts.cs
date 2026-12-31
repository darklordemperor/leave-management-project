namespace LeaveManagement.Leave.Contracts;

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
