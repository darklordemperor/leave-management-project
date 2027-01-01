using System.Security.Claims;
using System.Text;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Leave;

internal static class CalendarFeedEndpoints
{
    public static void MapCalendarFeedEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/team/calendar/feed-token", async (
            ClaimsPrincipal user,
            CalendarFeedService service,
            CancellationToken cancellationToken) =>
            ApiResults.Ok(await service.GetOrCreateTokenAsync(user.GetUserId(), rotate: false, cancellationToken)))
        .RequireAuthorization()
        .WithSummary("Get iCal feed token")
        .WithDescription("Returns the signed-in user's personal iCal (.ics) subscription URL.");

        app.MapPost("/api/team/calendar/feed-token/rotate", async (
            ClaimsPrincipal user,
            CalendarFeedService service,
            CancellationToken cancellationToken) =>
            ApiResults.Ok(await service.GetOrCreateTokenAsync(user.GetUserId(), rotate: true, cancellationToken)))
        .RequireAuthorization()
        .WithSummary("Rotate iCal feed token")
        .WithDescription("Generates a new personal iCal (.ics) subscription token, invalidating the previous URL.");

        app.MapGet("/api/team/calendar.ics", async (
            string token,
            string? lang,
            CalendarFeedService service,
            CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(token))
            {
                return ApiResults.Unauthorized("Feed token is required", "FEED_TOKEN_REQUIRED");
            }

            var ics = await service.BuildAsync(token.Trim(), lang == "th", cancellationToken);
            return ics is null
                ? ApiResults.Unauthorized("Invalid feed token", "INVALID_FEED_TOKEN")
                : Results.File(Encoding.UTF8.GetBytes(ics), "text/calendar; charset=utf-8", "team-leave-calendar.ics");
        })
        .WithSummary("Subscribe to team iCal feed")
        .WithDescription("Returns an RFC 5545 iCalendar (.ics) feed of team leave entries and public holidays authenticated by personal token. With lang=th it is in Thai.");
    }
}
