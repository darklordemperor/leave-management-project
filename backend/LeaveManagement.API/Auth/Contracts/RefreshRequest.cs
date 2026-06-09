namespace LeaveManagement.API.Auth.Contracts;

/// <summary>
/// Optional refresh request body. The refresh token can also be read from the HttpOnly cookie.
/// </summary>
/// <param name="RefreshToken">Refresh token to rotate when no cookie is present.</param>
public sealed record RefreshRequest(string? RefreshToken);
