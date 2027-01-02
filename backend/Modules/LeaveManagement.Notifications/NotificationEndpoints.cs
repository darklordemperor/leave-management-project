using System.Net.Mail;
using System.Security.Claims;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Notifications.Contracts;
using LeaveManagement.Notifications.Domain;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Notifications;

internal static class NotificationEndpoints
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

            var notifications = await notificationService.ListOwnAsync(user.GetUserId(), page, cancellationToken);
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
            var updated = await notificationService.MarkReadAsync(id, user.GetUserId(), cancellationToken);
            return updated ? ApiResults.NoData() : ApiResults.NotFound();
        })
        .WithSummary("Mark notification as read")
        .WithDescription("Marks a single notification as read when it belongs to the authenticated user.");

        group.MapPatch("/read-all", async (
            ClaimsPrincipal user,
            NotificationService notificationService,
            CancellationToken cancellationToken) =>
        {
            await notificationService.MarkAllReadAsync(user.GetUserId(), cancellationToken);
            return ApiResults.NoData();
        })
        .WithSummary("Mark all notifications as read")
        .WithDescription("Marks all notifications owned by the authenticated user as read.");

        group.MapGet("/preferences", async (
            ClaimsPrincipal user,
            NotificationService notificationService,
            CancellationToken cancellationToken) =>
        {
            var pref = await notificationService.GetPreferenceAsync(user.GetUserId(), cancellationToken);
            return ApiResults.Ok(pref);
        })
        .WithSummary("Get notification preferences")
        .WithDescription("Returns the signed-in user's email notification preference, and how often they get a summary.");

        group.MapPut("/preferences", async (
            UpdateNotificationPreferenceRequest request,
            ClaimsPrincipal user,
            NotificationService notificationService,
            EmailConfirmationService confirmation,
            IPasswordVerifier passwords,
            CancellationToken cancellationToken) =>
        {
            var email = request.EmailAddress?.Trim();
            if (request.EmailEnabled && string.IsNullOrWhiteSpace(email))
            {
                return ApiResults.BadRequest("An email address is required when email notifications are enabled.", "INVALID_EMAIL");
            }

            if (!string.IsNullOrWhiteSpace(email)
                && (email.Length > NotificationPreference.MaxEmailLength || !MailAddress.TryCreate(email, out _)))
            {
                return ApiResults.BadRequest("Please provide a valid email address.", "INVALID_EMAIL");
            }

            if (request.SummaryEmail is not (null or "Off" or "Daily" or "Weekly"))
            {
                return ApiResults.BadRequest("Choose Off, Daily, or Weekly for the summary email.", "INVALID_SUMMARY_EMAIL");
            }

            // Password reset links go there, so with a stolen session alone somebody could take over the account
            var current = await notificationService.GetPreferenceAsync(user.GetUserId(), cancellationToken);
            var changed = (string.IsNullOrEmpty(email) ? null : email) != current.EmailAddress;
            if (changed && !await passwords.VerifyPasswordAsync(user.GetUserId(), request.CurrentPassword, cancellationToken))
            {
                return ApiResults.BadRequest("Current password is incorrect.", "CURRENT_PASSWORD_REQUIRED");
            }

            var updated = await notificationService.UpdatePreferenceAsync(user.GetUserId(), request, cancellationToken);
            if (changed && updated.EmailAddress is not null)
            {
                // The address is saved either way, and the user can ask for another code
                await confirmation.SendCodeAsync(user.GetUserId(), cancellationToken);
            }

            return ApiResults.Ok(updated);
        })
        .WithSummary("Update notification preferences")
        .WithDescription("Enables or disables email notifications and stores the user's email address, which also gets password reset links. Changing the address needs currentPassword, and sends a code to the new one. With summaryEmail, managers and HR admins get a daily or weekly email with the open requests and who is away.");

        group.MapPost("/preferences/email-code", async (
            ClaimsPrincipal user,
            EmailConfirmationService confirmation,
            CancellationToken cancellationToken) =>
        {
            var problem = await confirmation.SendCodeAsync(user.GetUserId(), cancellationToken);
            return problem is var (message, code) ? ApiResults.BadRequest(message, code) : ApiResults.NoData();
        })
        .WithSummary("Send another email code")
        .WithDescription("Sends a code to the address of the signed-in user when it is not confirmed yet, at most once a minute. Codes from before stop working.");

        group.MapPost("/preferences/confirm-email", async (
            ConfirmEmailRequest request,
            ClaimsPrincipal user,
            EmailConfirmationService confirmation,
            CancellationToken cancellationToken) =>
        {
            return await confirmation.ConfirmAsync(user.GetUserId(), request.Code, cancellationToken)
                ? ApiResults.NoData()
                : ApiResults.BadRequest("The code is wrong or expired.", "INVALID_EMAIL_CODE");
        })
        .WithSummary("Confirm the email address")
        .WithDescription("Confirms the address with the code from the email, which works for 30 minutes and 5 attempts. Password reset links only go to confirmed addresses.");

        return group;
    }
}
