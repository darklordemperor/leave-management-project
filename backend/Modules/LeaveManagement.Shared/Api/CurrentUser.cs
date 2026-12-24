using System.Security.Claims;

namespace LeaveManagement.Shared.Api;

public static class CurrentUser
{
    public static Guid GetUserId(this ClaimsPrincipal user)
    {
        var id = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        return Guid.Parse(id!);
    }
}
