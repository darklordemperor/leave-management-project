using System.Security.Claims;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Leave;

internal static class TeamEndpoints
{
    private const int MaxLimit = 1000;
    private const int MaxDays = 366;

    public static void MapTeamEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/team/leave-limit", async (
            ClaimsPrincipal user,
            TeamService teamService,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.Manager))
            {
                return ApiResults.Forbidden();
            }

            var limit = await teamService.GetLimitAsync(user.GetUserId(), cancellationToken);
            return limit is null ? ApiResults.NotFound() : ApiResults.Ok(limit);
        })
        .RequireAuthorization()
        .WithSummary("Get the leave limit of the team")
        .WithDescription("Manager-only: how many people of the own team may be away on the same day, or null for no limit.");

        app.MapPut("/api/team/leave-limit", async (
            TeamLeaveLimit request,
            ClaimsPrincipal user,
            TeamService teamService,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.Manager))
            {
                return ApiResults.Forbidden();
            }

            if (request.MaxAwayPerDay is < 1 or > MaxLimit)
            {
                return ApiResults.BadRequest($"The limit must be 1 to {MaxLimit}, or empty for no limit", "INVALID_LIMIT");
            }

            return await teamService.SetLimitAsync(user.GetUserId(), request.MaxAwayPerDay, cancellationToken)
                ? ApiResults.Ok(request)
                : ApiResults.NotFound();
        })
        .RequireAuthorization()
        .WithSummary("Set the leave limit of the team")
        .WithDescription("Manager-only: how many people of the own team may be away on the same day, or null for no limit. Pending and approved requests count, sick leave and weekends do not. Requests that exist already stay, also above the limit.");

        app.MapGet("/api/leave-availability", async (
            DateOnly from,
            DateOnly to,
            ClaimsPrincipal user,
            TeamService teamService,
            CancellationToken cancellationToken) =>
        {
            if (user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            if (to < from || to.DayNumber - from.DayNumber >= MaxDays)
            {
                return ApiResults.BadRequest($"The period must have 1 to {MaxDays} days", "INVALID_DATE_RANGE");
            }

            var availability = await teamService.GetAvailabilityAsync(user.GetUserId(), from, to, cancellationToken);
            return availability is null ? ApiResults.NotFound() : ApiResults.Ok(availability);
        })
        .RequireAuthorization()
        .WithSummary("Get what is left")
        .WithDescription("For employees and managers: the days left of the own balances, also of the years that have not started, and the days of a period of up to 366 days on which the team is full.");

        app.MapGet("/api/team/calendar", async (
            DateOnly from,
            DateOnly to,
            ClaimsPrincipal user,
            TeamService teamService,
            CancellationToken cancellationToken) =>
        {
            if (to < from || to.DayNumber - from.DayNumber >= MaxDays)
            {
                return ApiResults.BadRequest($"The period must have 1 to {MaxDays} days", "INVALID_DATE_RANGE");
            }

            var calendar = await teamService.GetCalendarAsync(user.GetUserId(), user.GetRole(), from, to, cancellationToken);
            return ApiResults.Ok(calendar);
        })
        .RequireAuthorization()
        .WithSummary("Get team leave calendar")
        .WithDescription("Returns pending and approved team leave entries plus public holidays for a period of up to 366 days.");
    }
}
