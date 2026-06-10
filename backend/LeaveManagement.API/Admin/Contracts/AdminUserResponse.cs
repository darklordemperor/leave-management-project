namespace LeaveManagement.API.Admin.Contracts;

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
    DateTime CreatedAt);
