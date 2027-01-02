using System.Security.Claims;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Leave;

internal static class ActivityArchiveEndpoints
{
    public static void MapActivityArchiveEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/activity-archives").RequireAuthorization();

        group.MapGet("/", async (ClaimsPrincipal user, ActivityArchiveService service, CancellationToken cancellationToken) =>
            user.IsRole(UserRole.HRAdmin)
                ? ApiResults.Ok(await service.ListAsync(cancellationToken))
                : ApiResults.Forbidden())
        .WithSummary("List archived activity")
        .WithDescription("HR admin-only: returns the months of the activity log that are in files, because they are older than activityLogRetentionMonths of the leave policy.");

        group.MapGet("/{id:guid}", async (
            Guid id,
            ClaimsPrincipal user,
            ActivityArchiveService service,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            return await service.OpenAsync(id, cancellationToken) is var (content, fileName)
                ? Results.Stream(content, "text/csv; charset=utf-8", fileName)
                : ApiResults.NotFound();
        })
        .WithSummary("Download archived activity")
        .WithDescription("HR admin-only: returns one month of the activity log as a UTF-8 CSV file.");
    }
}
