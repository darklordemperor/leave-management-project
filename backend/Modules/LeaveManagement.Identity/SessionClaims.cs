using System.Security.Claims;

namespace LeaveManagement.Identity;

internal static class SessionClaims
{
    /// <summary>Null for a token from before sessions could be ended one by one.</summary>
    public static Guid? GetSessionId(this ClaimsPrincipal user)
    {
        return Guid.TryParse(user.FindFirstValue(TokenService.SessionClaim), out var id) ? id : null;
    }
}
