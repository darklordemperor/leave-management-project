using System.Security.Claims;
using LeaveManagement.Notifications.Contracts;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Notifications;

internal static class PushEndpoints
{
    public static void MapPushEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/notifications/push").RequireAuthorization();

        group.MapGet("/", (PushService service) => ApiResults.Ok(service.GetSettings()))
        .WithSummary("Get the key for push messages")
        .WithDescription("Returns the public key with which a browser subscribes, or null when PUSH_PRIVATE_KEY is not set.");

        group.MapPost("/subscribe", async (
            PushSubscriptionRequest request,
            ClaimsPrincipal user,
            PushService service,
            CancellationToken cancellationToken) =>
        {
            return await service.SubscribeAsync(user.GetUserId(), request, cancellationToken) is { } problem
                ? ApiResults.BadRequest(problem, problem == PushService.Off ? "PUSH_OFF" : "INVALID_PUSH_SUBSCRIPTION")
                : ApiResults.NoData();
        })
        .WithSummary("Turn on push messages for a browser")
        .WithDescription("From now on the browser also shows notifications while the app is closed. They do not say who or what they are about. A browser belongs to the user who turned it on last, and a user has at most 10.");

        group.MapPost("/unsubscribe", async (
            PushUnsubscribeRequest request,
            ClaimsPrincipal user,
            PushService service,
            CancellationToken cancellationToken) =>
        {
            await service.UnsubscribeAsync(user.GetUserId(), request.Endpoint, cancellationToken);
            return ApiResults.NoData();
        })
        .WithSummary("Turn off push messages for a browser")
        .WithDescription("Forgets the browser. Nothing happens when it is not known.");
    }
}
