using LeaveManagement.Identity.Domain;

namespace LeaveManagement.Identity.Contracts;

/// <summary>
/// Authentication token pair returned after register, login, or refresh.
/// </summary>
/// <param name="AccessToken">JWT access token used in the Authorization bearer header.</param>
/// <param name="RefreshToken">Opaque refresh token also stored in an HttpOnly cookie.</param>
public sealed record AuthResponse(string AccessToken, string RefreshToken);
