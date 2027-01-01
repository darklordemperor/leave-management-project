using LeaveManagement.Shared.Api;

namespace LeaveManagement.Leave.Contracts;

/// <summary>The profile of a manager or an employee. Only employees can have a manager.</summary>
/// <param name="UserId">The user.</param>
/// <param name="FirstName">First name.</param>
/// <param name="LastName">Last name.</param>
/// <param name="Department">Department.</param>
/// <param name="ManagerId">Who decides about the leave, or null for HR.</param>
/// <param name="AnnualLeaveBalance">Annual days left.</param>
/// <param name="SickLeaveBalance">Sick days left.</param>
/// <param name="OtherLeaveBalances">Days left of the types that HR added.</param>
/// <param name="WorkingDays">The days of the week on which they work, such as Monday.</param>
/// <param name="LastWorkingDay">When the employment ends, or null.</param>
/// <param name="AnnualDaysTooMany">Annual days used beyond the part of the year until then.</param>
/// <param name="EmployedSince">When the work began, if that was before the account.</param>
public sealed record StaffMember(
    Guid UserId,
    string FirstName,
    string LastName,
    string Department,
    Guid? ManagerId,
    decimal? AnnualLeaveBalance = null,
    decimal? SickLeaveBalance = null,
    IReadOnlyDictionary<string, decimal>? OtherLeaveBalances = null,
    IReadOnlyList<string>? WorkingDays = null,
    DateOnly? LastWorkingDay = null,
    decimal AnnualDaysTooMany = 0,
    DateOnly? EmployedSince = null);

public sealed record LeaveActivity(
    Guid Id,
    string Action,
    Guid ActorUserId,
    string Message,
    DateTime CreatedAt,
    Guid? LeaveRequestId);

public sealed record LeaveReportRow(
    Guid Id,
    Guid EmployeeId,
    string EmployeeName,
    string Department,
    string LeaveType,
    DateOnly StartDate,
    DateOnly EndDate,
    decimal Days,
    string HalfDay,
    string Status,
    string Reason,
    string? RejectionReason,
    DateTime CreatedAt);

/// <summary>What other modules may know about staff and their leave.</summary>
public interface IStaffDirectory
{
    Task<IReadOnlyList<StaffMember>> ListStaffAsync(CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Guid, StaffMember>> GetStaffByUserIdsAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken);

    Task<bool> UpdateEmployeeManagerAsync(
        Guid hrAdminUserId,
        Guid employeeUserId,
        Guid? managerUserId,
        string? managerUsername,
        CancellationToken cancellationToken);

    /// <summary>The names of the leave types of HR with a balance.</summary>
    Task<IReadOnlyCollection<string>> ListOtherBalanceTypesAsync(CancellationToken cancellationToken);

    /// <summary>Other balances are by leave type. Those that are missing stay as they are.</summary>
    Task<bool> UpdateEmployeeBalanceAsync(
        Guid hrAdminUserId,
        Guid employeeUserId,
        decimal annualLeaveBalance,
        decimal sickLeaveBalance,
        IReadOnlyDictionary<string, decimal> otherLeaveBalances,
        CancellationToken cancellationToken);

    /// <summary>Returns false when there is no such employee or manager. Without employedSince the account began with the work.</summary>
    Task<bool> UpdateProfileAsync(
        Guid hrAdminUserId,
        Guid userId,
        string firstName,
        string lastName,
        string department,
        DateOnly? employedSince,
        CancellationToken cancellationToken);

    /// <summary>
    /// For leave from now on: requests that exist keep their price. Returns an error for an unknown day or none, and false
    /// when there is no such profile.
    /// </summary>
    Task<(bool Found, string? Error)> UpdateWorkingDaysAsync(
        Guid hrAdminUserId,
        Guid userId,
        IReadOnlyCollection<string>? workingDays,
        CancellationToken cancellationToken);

    /// <summary>What the rollover would do to everybody. Changes nothing.</summary>
    Task<RolloverPreviewResponse> PreviewYearlyRolloverAsync(RunRolloverRequest request, CancellationToken cancellationToken);

    /// <summary>Without a result and an error, the year was started before.</summary>
    Task<(YearlyRolloverResponse? Result, string? Error)> RunYearlyRolloverAsync(
        Guid hrAdminUserId,
        RunRolloverRequest request,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<YearlyRolloverResponse>> ListRolloversAsync(CancellationToken cancellationToken);

    /// <summary>All of them, newest first, in batches, so that only one batch is in memory.</summary>
    IAsyncEnumerable<IReadOnlyList<LeaveReportRow>> ReadLeaveRequestsForReportAsync(
        DateOnly? dateFrom,
        DateOnly? dateTo,
        string? status,
        string? department,
        CancellationToken cancellationToken);

    /// <summary>All of it, newest first, in batches, so that only one batch is in memory.</summary>
    IAsyncEnumerable<IReadOnlyList<LeaveActivity>> ReadActivityForReportAsync(
        DateOnly? dateFrom,
        DateOnly? dateTo,
        CancellationToken cancellationToken);

    /// <summary>What happened to leave requests, newest first.</summary>
    Task<Page<LeaveActivity>> ListActivityAsync(PageRequest page, CancellationToken cancellationToken);
}
