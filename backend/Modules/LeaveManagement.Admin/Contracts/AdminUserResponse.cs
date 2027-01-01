namespace LeaveManagement.Admin.Contracts;

/// <summary>
/// User summary shown in the HR admin area.
/// </summary>
/// <param name="Id">User identifier.</param>
/// <param name="Username">Login username.</param>
/// <param name="Role">User role.</param>
/// <param name="FirstName">Profile first name when available.</param>
/// <param name="LastName">Profile last name when available.</param>
/// <param name="Department">Profile department when available.</param>
/// <param name="ManagerUsername">Assigned manager username for employees.</param>
/// <param name="CreatedAt">UTC creation timestamp.</param>
/// <param name="AnnualLeaveBalance">Annual days left.</param>
/// <param name="SickLeaveBalance">Sick days left.</param>
/// <param name="IsActive">Whether the user can sign in.</param>
/// <param name="IsLockedOut">Whether wrong passwords locked the account for now.</param>
/// <param name="HasTwoFactor">Whether sign-in needs a code.</param>
/// <param name="OtherLeaveBalances">Days left of the types that HR added.</param>
/// <param name="WorkingDays">The days of the week on which they work, such as Monday.</param>
/// <param name="LastWorkingDay">When the employment ends, or null.</param>
/// <param name="AnnualDaysTooMany">Annual days used beyond the part of the year until then. Nothing is deducted for them.</param>
/// <param name="EmployedSince">When the work began, if that was before the account. For the years of service.</param>
public sealed record AdminUserResponse(
    Guid Id,
    string Username,
    string Role,
    string? FirstName,
    string? LastName,
    string? Department,
    string? ManagerUsername,
    DateTime CreatedAt,
    decimal? AnnualLeaveBalance = null,
    decimal? SickLeaveBalance = null,
    bool IsActive = true,
    bool IsLockedOut = false,
    bool HasTwoFactor = false,
    IReadOnlyDictionary<string, decimal>? OtherLeaveBalances = null,
    IReadOnlyList<string>? WorkingDays = null,
    DateOnly? LastWorkingDay = null,
    decimal AnnualDaysTooMany = 0,
    DateOnly? EmployedSince = null);

/// <summary>Request to set the days of the week on which somebody works, such as Monday.</summary>
public sealed record UpdateWorkingDaysRequest(IReadOnlyList<string> WorkingDays);

/// <summary>Request to assign or clear an employee's manager.</summary>
public sealed record UpdateEmployeeManagerRequest(string? ManagerUsername);

/// <summary>Request to correct the profile of an employee or a manager.</summary>
/// <param name="FirstName">First name.</param>
/// <param name="LastName">Last name.</param>
/// <param name="Department">One of the departments.</param>
/// <param name="EmployedSince">When the work began, or null when it began with the account.</param>
public sealed record UpdateUserProfileRequest(
    string FirstName,
    string LastName,
    string Department,
    DateOnly? EmployedSince = null);

/// <summary>
/// Request to adjust the annual and sick leave balances of an employee or a manager, and optionally those of added leave types by name.
/// </summary>
public sealed record UpdateEmployeeBalanceRequest(
    decimal AnnualLeaveBalance,
    decimal SickLeaveBalance,
    IReadOnlyDictionary<string, decimal>? OtherLeaveBalances = null);
