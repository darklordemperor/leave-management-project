using System.Security.Claims;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Leave;

internal static class AnalyticsEndpoints
{
    public static void MapAnalyticsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/admin/analytics/summary", async (
            int? year,
            ClaimsPrincipal user,
            AnalyticsService service,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin) && !user.IsRole(UserRole.Manager))
            {
                return ApiResults.Forbidden();
            }

            var targetYear = year ?? DateTime.UtcNow.Year;
            if (targetYear is < 2020 or > 2100)
            {
                return ApiResults.BadRequest("Invalid year", "INVALID_YEAR");
            }

            return ApiResults.Ok(await service.GetSummaryAsync(
                targetYear, user.GetUserId(), user.GetRole(), cancellationToken));
        })
        .RequireAuthorization()
        .WithSummary("Get leave analytics summary")
        .WithDescription("Yearly leave trends by month, department, type, and average approval hours: of everybody for an HR admin, and of the own team for a manager.");
    }
}
