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
    IReadOnlyDictionary<string, decimal>? OtherLeaveBalances = null);

/// <summary>Request to assign or clear an employee's manager.</summary>
public sealed record UpdateEmployeeManagerRequest(string? ManagerUsername);

/// <summary>Request to correct the name or the department of an employee or a manager.</summary>
public sealed record UpdateUserProfileRequest(string FirstName, string LastName, string Department);

/// <summary>
/// Request to adjust the annual and sick leave balances of an employee or a manager, and optionally those of added leave types by name.
/// </summary>
public sealed record UpdateEmployeeBalanceRequest(
    decimal AnnualLeaveBalance,
    decimal SickLeaveBalance,
    IReadOnlyDictionary<string, decimal>? OtherLeaveBalances = null);
