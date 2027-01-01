namespace LeaveManagement.Identity.Contracts;

/// <summary>
/// Credentials used to sign in an existing user.
/// </summary>
/// <param name="Username">Unique username.</param>
/// <param name="Password">Plain-text password submitted over HTTPS.</param>
/// <param name="NewPassword">Replaces the password at the same time, after the answer PASSWORD_CHANGE_REQUIRED.</param>
public sealed record LoginRequest(string Username, string Password, string? NewPassword = null);
