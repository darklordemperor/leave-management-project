using System.Security.Claims;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Notifications;

internal static class DeadLetterEndpoints
{
    public static void MapDeadLetterEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/failed-events").RequireAuthorization();

        group.MapGet("/", async (
            ClaimsPrincipal user,
            DeadLetterService service,
            int? limit,
            string? cursor,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            return PageRequest.TryCreate(limit, cursor, out var page)
                ? ApiResults.Ok(await service.ListAsync(page, cancellationToken))
                : ApiResults.InvalidPage();
        })
        .WithSummary("List failed events")
        .WithDescription("HR admin-only: returns one page of the leave events that did not become a notification (dead letters), newest first.");

        group.MapPost("/{id:guid}/retry", async (
            Guid id,
            ClaimsPrincipal user,
            DeadLetterService service,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            return await service.RetryAsync(id, cancellationToken) switch
            {
                RetryResult.Done => ApiResults.NoData("Event handled"),
                RetryResult.NotFound => ApiResults.NotFound(),
                _ => ApiResults.Conflict("The event failed again", "EVENT_FAILED_AGAIN")
            };
        })
        .WithSummary("Retry a failed event")
        .WithDescription("HR admin-only: handles the event again at once. Returns 409 EVENT_FAILED_AGAIN when it still fails, and the list then has the new reason. An event that was handled before does not become a second notification.");

        group.MapDelete("/{id:guid}", async (
            Guid id,
            ClaimsPrincipal user,
            DeadLetterService service,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            return await service.DeleteAsync(id, cancellationToken) ? ApiResults.NoData("Event removed") : ApiResults.NotFound();
        })
        .WithSummary("Remove a failed event")
        .WithDescription("HR admin-only: takes an event out of the list without a notification. It stays in the topic of the dead letters.");
    }
}
