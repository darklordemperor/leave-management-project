using System.Security.Claims;
using LeaveManagement.API.Api;

namespace LeaveManagement.API.Notifications;

public static class NotificationEndpoints
{
    public static RouteGroupBuilder MapNotificationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/notifications").RequireAuthorization();

        group.MapGet("/", async (
            ClaimsPrincipal user,
            NotificationService notificationService,
            int? limit,
            string? cursor,
            CancellationToken cancellationToken) =>
        {
            if (!PageRequest.TryCreate(limit, cursor, out var page))
            {
                return ApiResults.InvalidPage();
            }

            var notifications = await notificationService.ListOwnAsync(GetUserId(user), page, cancellationToken);
            return ApiResults.Ok(notifications);
        })
        .WithSummary("List notifications")
        .WithDescription("Returns one page of the authenticated user's notifications, unread first and then newest first, and the number of all unread ones.");

        group.MapPatch("/{id:guid}/read", async (
            Guid id,
            ClaimsPrincipal user,
            NotificationService notificationService,
            CancellationToken cancellationToken) =>
        {
            var updated = await notificationService.MarkReadAsync(id, GetUserId(user), cancellationToken);
            return updated ? ApiResults.NoData() : ApiResults.NotFound();
        })
        .WithSummary("Mark notification as read")
        .WithDescription("Marks a single notification as read when it belongs to the authenticated user.");

        group.MapPatch("/read-all", async (
            ClaimsPrincipal user,
            NotificationService notificationService,
            CancellationToken cancellationToken) =>
        {
            await notificationService.MarkAllReadAsync(GetUserId(user), cancellationToken);
            return ApiResults.NoData();
        })
        .WithSummary("Mark all notifications as read")
        .WithDescription("Marks all notifications owned by the authenticated user as read.");

        return group;
    }

    private static Guid GetUserId(ClaimsPrincipal user)
    {
        var id = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        return Guid.Parse(id!);
    }
}
