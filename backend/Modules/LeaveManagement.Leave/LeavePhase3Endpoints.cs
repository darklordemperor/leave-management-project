using System.Security.Claims;
using System.Text;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Leave;

internal static class LeavePhase3Endpoints
{
    public static void MapLeavePhase3Endpoints(this IEndpointRouteBuilder app)
    {
        // --- Attachments ---
        var attachments = app.MapGroup("/api/leave-requests/{id:guid}/attachments").RequireAuthorization();

        attachments.MapPost("/", async (
            Guid id,
            IFormFile file,
            ClaimsPrincipal user,
            LeavePhase3Service service,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.Employee))
            {
                return ApiResults.Forbidden();
            }

            var (attachment, error, status) = await service.UploadAttachmentAsync(id, user.GetUserId(), file, cancellationToken);
            return status switch
            {
                StatusCodes.Status404NotFound => ApiResults.NotFound(),
                StatusCodes.Status403Forbidden => ApiResults.Forbidden(),
                StatusCodes.Status400BadRequest => ApiResults.BadRequest(error ?? "Invalid file", "INVALID_ATTACHMENT"),
                _ => ApiResults.Ok(attachment!)
            };
        })
        .DisableAntiforgery()
        .WithSummary("Upload leave attachment")
        .WithDescription("Employee-only: uploads a PDF/PNG/JPEG/WebP supporting document (max 5 MB) for a leave request.");

        attachments.MapGet("/", async (
            Guid id,
            ClaimsPrincipal user,
            LeavePhase3Service service,
            CancellationToken cancellationToken) =>
        {
            var (items, status) = await service.ListAttachmentsAsync(id, user.GetUserId(), user.GetRole(), cancellationToken);
            return status switch
            {
                StatusCodes.Status404NotFound => ApiResults.NotFound(),
                StatusCodes.Status403Forbidden => ApiResults.Forbidden(),
                _ => ApiResults.Ok(items!)
            };
        })
        .WithSummary("List leave attachments")
        .WithDescription("Lists attachments for a leave request visible to the owner, manager/delegate, or HR admin.");

        attachments.MapGet("/{attachmentId:guid}", async (
            Guid id,
            Guid attachmentId,
            ClaimsPrincipal user,
            LeavePhase3Service service,
            CancellationToken cancellationToken) =>
        {
            var (path, fileName, contentType, status) = await service.GetAttachmentFileAsync(
                id, attachmentId, user.GetUserId(), user.GetRole(), cancellationToken);
            return status switch
            {
                StatusCodes.Status404NotFound => ApiResults.NotFound(),
                StatusCodes.Status403Forbidden => ApiResults.Forbidden(),
                _ => Results.File(path!, contentType!, fileName)
            };
        })
        .WithSummary("Download leave attachment")
        .WithDescription("Downloads a leave request attachment file.");

        attachments.MapDelete("/{attachmentId:guid}", async (
            Guid id,
            Guid attachmentId,
            ClaimsPrincipal user,
            LeavePhase3Service service,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.Employee))
            {
                return ApiResults.Forbidden();
            }

            var status = await service.DeleteAttachmentAsync(id, attachmentId, user.GetUserId(), cancellationToken);
            return status switch
            {
                StatusCodes.Status404NotFound => ApiResults.NotFound(),
                StatusCodes.Status403Forbidden => ApiResults.Forbidden(),
                StatusCodes.Status409Conflict => ApiResults.Conflict("Attachments can only be deleted while pending", "REQUEST_NOT_PENDING"),
                _ => ApiResults.NoData("Attachment deleted")
            };
        })
        .WithSummary("Delete leave attachment")
        .WithDescription("Employee-only: deletes an attachment from a pending leave request.");

        // --- Manager Delegations ---
        var delegations = app.MapGroup("/api/team/delegations").RequireAuthorization();

        delegations.MapGet("/", async (
            ClaimsPrincipal user,
            LeavePhase3Service service,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.Manager))
            {
                return ApiResults.Forbidden();
            }

            return ApiResults.Ok(await service.ListDelegationsAsync(user.GetUserId(), cancellationToken));
        })
        .WithSummary("List manager delegations")
        .WithDescription("Manager-only: lists active and scheduled approval delegations.");

        delegations.MapPost("/", async (
            CreateDelegationRequest request,
            ClaimsPrincipal user,
            LeavePhase3Service service,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.Manager))
            {
                return ApiResults.Forbidden();
            }

            var (created, error) = await service.CreateDelegationAsync(user.GetUserId(), request, cancellationToken);
            return error is not null
                ? ApiResults.BadRequest(error, "INVALID_DELEGATION")
                : ApiResults.Ok(created!);
        })
        .WithSummary("Create manager delegation")
        .WithDescription("Manager-only: delegates team leave approval authority to another manager for a date range.");

        delegations.MapDelete("/{id:guid}", async (
            Guid id,
            ClaimsPrincipal user,
            LeavePhase3Service service,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.Manager))
            {
                return ApiResults.Forbidden();
            }

            return await service.DeleteDelegationAsync(user.GetUserId(), id, cancellationToken)
                ? ApiResults.NoData("Delegation revoked")
                : ApiResults.NotFound();
        })
        .WithSummary("Revoke manager delegation")
        .WithDescription("Manager-only: deletes a delegation.");

        // --- Leave Policy ---
        app.MapGet("/api/leave-policy", async (LeavePhase3Service service, CancellationToken cancellationToken) =>
            ApiResults.Ok(await service.GetPolicyAsync(cancellationToken)))
        .RequireAuthorization()
        .WithSummary("Get leave policy")
        .WithDescription("Returns organization-wide leave defaults, advance notice rules, and sick attachment thresholds.");

        app.MapPut("/api/leave-policy", async (
            UpdateLeavePolicyRequest request,
            ClaimsPrincipal user,
            LeavePhase3Service service,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            if (request.DefaultAnnualDays < 0 || request.DefaultSickDays < 0
                || request.AnnualMinNoticeDays is < 0 or > 365
                || request.SickAttachmentThresholdDays < 0)
            {
                return ApiResults.BadRequest("Invalid leave policy values", "INVALID_POLICY");
            }

            return ApiResults.Ok(await service.UpdatePolicyAsync(request, cancellationToken));
        })
        .RequireAuthorization()
        .WithSummary("Update leave policy")
        .WithDescription("HR admin-only: updates organization-wide leave policy settings.");

        // --- iCal Calendar Feed ---
        app.MapGet("/api/team/calendar/feed-token", async (
            ClaimsPrincipal user,
            LeavePhase3Service service,
            CancellationToken cancellationToken) =>
            ApiResults.Ok(await service.GetOrCreateFeedTokenAsync(user.GetUserId(), rotate: false, cancellationToken)))
        .RequireAuthorization()
        .WithSummary("Get iCal feed token")
        .WithDescription("Returns the signed-in user's personal iCal (.ics) subscription URL.");

        app.MapPost("/api/team/calendar/feed-token/rotate", async (
            ClaimsPrincipal user,
            LeavePhase3Service service,
            CancellationToken cancellationToken) =>
            ApiResults.Ok(await service.GetOrCreateFeedTokenAsync(user.GetUserId(), rotate: true, cancellationToken)))
        .RequireAuthorization()
        .WithSummary("Rotate iCal feed token")
        .WithDescription("Generates a new personal iCal (.ics) subscription token, invalidating the previous URL.");

        app.MapGet("/api/team/calendar.ics", async (
            string token,
            LeavePhase3Service service,
            CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(token))
            {
                return ApiResults.Unauthorized("Feed token is required", "FEED_TOKEN_REQUIRED");
            }

            var ics = await service.BuildIcalFeedAsync(token.Trim(), cancellationToken);
            return ics is null
                ? ApiResults.Unauthorized("Invalid feed token", "INVALID_FEED_TOKEN")
                : Results.File(Encoding.UTF8.GetBytes(ics), "text/calendar; charset=utf-8", "team-leave-calendar.ics");
        })
        .WithSummary("Subscribe to team iCal feed")
        .WithDescription("Returns an RFC 5545 iCalendar (.ics) feed of team leave entries and public holidays authenticated by personal token.");

        // --- Analytics ---
        app.MapGet("/api/admin/analytics/summary", async (
            int? year,
            ClaimsPrincipal user,
            LeavePhase3Service service,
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

            return ApiResults.Ok(await service.GetAnalyticsAsync(targetYear, cancellationToken));
        })
        .RequireAuthorization()
        .WithSummary("Get leave analytics summary")
        .WithDescription("HR admin and Manager endpoint returning yearly leave trends by month, department, type, and average approval hours.");
    }
}
