using System.Security.Claims;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Leave;

internal static class LeaveAttachmentEndpoints
{
    public static void MapLeaveAttachmentEndpoints(this IEndpointRouteBuilder app)
    {
        var attachments = app.MapGroup("/api/leave-requests/{id:guid}/attachments").RequireAuthorization();

        attachments.MapPost("/", async (
            Guid id,
            IFormFile file,
            ClaimsPrincipal user,
            LeaveAttachmentService service,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.Employee))
            {
                return ApiResults.Forbidden();
            }

            var (attachment, error, status) = await service.UploadAsync(id, user.GetUserId(), file, cancellationToken);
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
            LeaveAttachmentService service,
            CancellationToken cancellationToken) =>
        {
            var (items, status) = await service.ListAsync(id, user.GetUserId(), user.GetRole(), cancellationToken);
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
            LeaveAttachmentService service,
            CancellationToken cancellationToken) =>
        {
            var (content, fileName, contentType, status) = await service.GetFileAsync(
                id, attachmentId, user.GetUserId(), user.GetRole(), cancellationToken);
            return status switch
            {
                StatusCodes.Status404NotFound => ApiResults.NotFound(),
                StatusCodes.Status403Forbidden => ApiResults.Forbidden(),
                _ => Results.File(content!, contentType!, fileName)
            };
        })
        .WithSummary("Download leave attachment")
        .WithDescription("Downloads a leave request attachment file.");

        attachments.MapDelete("/{attachmentId:guid}", async (
            Guid id,
            Guid attachmentId,
            ClaimsPrincipal user,
            LeaveAttachmentService service,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.Employee))
            {
                return ApiResults.Forbidden();
            }

            var status = await service.DeleteAsync(id, attachmentId, user.GetUserId(), cancellationToken);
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
    }
}
