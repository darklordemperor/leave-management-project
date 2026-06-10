namespace LeaveManagement.API.Auth.Contracts;

/// <summary>
/// Registration payload for manager and employee users.
/// </summary>
/// <param name="Username">Unique username for login.</param>
/// <param name="Password">Plain-text password to hash with BCrypt.</param>
/// <param name="RegisterKey">Non-empty bootstrap registration key.</param>
/// <param name="Role">User role. Allowed values are Manager and Employee.</param>
/// <param name="FirstName">Profile first name.</param>
/// <param name="LastName">Profile last name.</param>
/// <param name="Department">Department name for the profile.</param>
/// <param name="ManagerUsername">Optional manager username to assign when registering an employee.</param>
public sealed record RegisterRequest(
    string Username,
    string Password,
    string RegisterKey,
    string Role,
    string FirstName,
    string LastName,
    string Department,
    string? ManagerUsername = null);
