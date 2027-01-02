using System.Security.Claims;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Notifications.Contracts;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Notifications;

internal static class WebhookEndpoints
{
    public static void MapWebhookEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/webhooks").RequireAuthorization();

        group.MapGet("/", async (ClaimsPrincipal user, WebhookService service, CancellationToken cancellationToken) =>
            user.IsRole(UserRole.HRAdmin)
                ? ApiResults.Ok(await service.ListAsync(cancellationToken))
                : ApiResults.Forbidden())
        .WithSummary("List webhooks")
        .WithDescription("HR admin-only: returns the other systems that get messages about approved leave, and how the messages went.");

        group.MapPost("/", async (
            CreateWebhookRequest request,
            ClaimsPrincipal user,
            WebhookService service,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            var (created, problem) = await service.CreateAsync(user.GetUserId(), request, cancellationToken);
            return created is not null
                ? ApiResults.Created($"/api/webhooks/{created.Webhook.Id}", created)
                : ApiResults.BadRequest(problem!, problem == WebhookService.TooMany ? "TOO_MANY_WEBHOOKS" : "INVALID_WEBHOOK");
        })
        .WithSummary("Add a webhook")
        .WithDescription("HR admin-only: from now on sends a signed message to the address when leave is approved, changed, or cancelled. Returns the secret for the signature, which nobody can see again. The address needs https and must not be in the internal network, unless its host is in WEBHOOK_ALLOWED_HOSTS.");

        group.MapPost("/{id:guid}/test", async (
            Guid id,
            ClaimsPrincipal user,
            WebhookService service,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            return await service.TestAsync(id, cancellationToken) switch
            {
                (false, _) => ApiResults.NotFound(),
                (_, null) => ApiResults.NoData("Message delivered"),
                var (_, error) => ApiResults.Conflict(error, "WEBHOOK_FAILED")
            };
        })
        .WithSummary("Test a webhook")
        .WithDescription("HR admin-only: sends a message of the type test at once. Returns 409 WEBHOOK_FAILED with the reason when it does not arrive.");

        group.MapPost("/{id:guid}/retry", async (
            Guid id,
            ClaimsPrincipal user,
            WebhookService service,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            return await service.RetryFailedAsync(id, cancellationToken) is null
                ? ApiResults.NotFound()
                : ApiResults.NoData("Messages are sent again");
        })
        .WithSummary("Send failed messages again")
        .WithDescription("HR admin-only: sends the messages again that were given up after six attempts.");

        group.MapDelete("/{id:guid}", async (
            Guid id,
            ClaimsPrincipal user,
            WebhookService service,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            return await service.DeleteAsync(user.GetUserId(), id, cancellationToken)
                ? ApiResults.NoData("Webhook deleted")
                : ApiResults.NotFound();
        })
        .WithSummary("Delete a webhook")
        .WithDescription("HR admin-only: removes the webhook with the messages that did not arrive yet.");
    }
}
