using System.Security.Claims;

namespace LeaveManagement.API.Notifications;

public static class NotificationEndpoints
{
    public static RouteGroupBuilder MapNotificationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/notifications").RequireAuthorization();

        group.MapGet("/", async (
            ClaimsPrincipal user,
            NotificationService notificationService,
            CancellationToken cancellationToken) =>
        {
            var notifications = await notificationService.ListOwnAsync(GetUserId(user), cancellationToken);
            return Results.Ok(notifications);
        });

        group.MapPatch("/{id:guid}/read", async (
            Guid id,
            ClaimsPrincipal user,
            NotificationService notificationService,
            CancellationToken cancellationToken) =>
        {
            var updated = await notificationService.MarkReadAsync(id, GetUserId(user), cancellationToken);
            return updated ? Results.NoContent() : Results.NotFound();
        });

        group.MapPatch("/read-all", async (
            ClaimsPrincipal user,
            NotificationService notificationService,
            CancellationToken cancellationToken) =>
        {
            await notificationService.MarkAllReadAsync(GetUserId(user), cancellationToken);
            return Results.NoContent();
        });

        return group;
    }

    private static Guid GetUserId(ClaimsPrincipal user)
    {
        var id = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        return Guid.Parse(id!);
    }
}
