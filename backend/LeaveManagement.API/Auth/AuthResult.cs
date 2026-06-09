using LeaveManagement.API.Auth.Contracts;

namespace LeaveManagement.API.Auth;

public sealed record AuthResult(
    string AccessToken,
    string RefreshToken,
    DateTime RefreshTokenExpiresAt)
{
    public AuthResponse ToResponse() => new(AccessToken, RefreshToken);
}
