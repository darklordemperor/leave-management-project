using LeaveManagement.Identity.Contracts;
using LeaveManagement.Identity.Domain;

namespace LeaveManagement.Identity;

internal sealed record AuthResult(
    string AccessToken,
    string RefreshToken,
    DateTime RefreshTokenExpiresAt)
{
    public AuthResponse ToResponse() => new(AccessToken, RefreshToken);
}
