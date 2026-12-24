using System.Security.Claims;
using LeaveManagement.API.Api;
using LeaveManagement.API.Domain.Enums;

namespace LeaveManagement.API.Admin;

public static class AdminEndpoints
{
    public static RouteGroupBuilder MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin").RequireAuthorization();

        group.MapGet("/users", async (
            ClaimsPrincipal user,
            AdminService adminService,
            CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(user))
            {
                return ApiResults.Forbidden();
            }

            var users = await adminService.ListUsersAsync(cancellationToken);
            return ApiResults.Ok(users);
        })
        .WithSummary("List users")
        .WithDescription("HR admin-only endpoint that returns all registered users with profile and manager assignment information.");

        group.MapGet("/activity-logs", async (
            ClaimsPrincipal user,
            AdminService adminService,
            int? limit,
            string? cursor,
            CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(user))
            {
                return ApiResults.Forbidden();
            }

            if (!PageRequest.TryCreate(limit, cursor, out var page))
            {
                return ApiResults.InvalidPage();
            }

            var logs = await adminService.ListActivityLogsAsync(page, cancellationToken);
            return ApiResults.Ok(logs);
        })
        .WithSummary("List activity logs")
        .WithDescription("HR admin-only endpoint that returns one page of leave request activity, newest first.");

        return group;
    }

    private static bool IsAdmin(ClaimsPrincipal user)
    {
        return string.Equals(user.FindFirstValue("role"), UserRole.HRAdmin.ToString(), StringComparison.OrdinalIgnoreCase);
    }
}
