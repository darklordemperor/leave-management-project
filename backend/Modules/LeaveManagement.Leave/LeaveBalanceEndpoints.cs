using System.Security.Claims;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Leave;

internal static class LeaveBalanceEndpoints
{
    public static void MapLeaveBalanceEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/leave-balance/history", async (
            Guid? employeeId,
            int? limit,
            string? cursor,
            ClaimsPrincipal user,
            LeaveBalanceService service,
            CancellationToken cancellationToken) =>
        {
            var userId = employeeId ?? user.GetUserId();
            if (userId != user.GetUserId() && !user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            if (!PageRequest.TryCreate(limit, cursor, out var page))
            {
                return ApiResults.InvalidPage();
            }

            return await service.ListChangesAsync(userId, page, cancellationToken) is { } changes
                ? ApiResults.Ok(changes)
                : ApiResults.NotFound();
        })
        .RequireAuthorization()
        .WithSummary("List changes of a leave balance")
        .WithDescription("Returns one page of what was added to and taken from the own leave balances, newest first, with the year, the reason, and who did it. HR admins send employeeId for somebody else.");
    }
}
