using System.Security.Claims;

namespace LeaveManagement.Identity.Contracts;

public static class UserRoleClaims
{
    public static UserRole GetRole(this ClaimsPrincipal user)
    {
        return Enum.Parse<UserRole>(user.FindFirstValue("role")!, ignoreCase: true);
    }

    public static bool IsRole(this ClaimsPrincipal user, UserRole role)
    {
        return string.Equals(user.FindFirstValue("role"), role.ToString(), StringComparison.OrdinalIgnoreCase);
    }
}
