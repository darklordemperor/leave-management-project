namespace LeaveManagement.Identity.Contracts;

/// <summary>
/// Credentials used to sign in an existing user.
/// </summary>
/// <param name="Username">Unique username.</param>
/// <param name="Password">Plain-text password submitted over HTTPS.</param>
public sealed record LoginRequest(string Username, string Password);
