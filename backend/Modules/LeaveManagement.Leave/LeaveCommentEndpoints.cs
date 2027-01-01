using System.Security.Claims;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Leave;

internal static class LeaveCommentEndpoints
{
    public static void MapLeaveCommentEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/leave-requests/{id:guid}/comments").RequireAuthorization();

        group.MapGet("/", async (
            Guid id,
            int? limit,
            string? cursor,
            ClaimsPrincipal user,
            LeaveCommentService service,
            CancellationToken cancellationToken) =>
        {
            if (!PageRequest.TryCreate(limit, cursor, out var page))
            {
                return ApiResults.InvalidPage();
            }

            return await service.ListAsync(id, user.GetUserId(), user.GetRole(), page, cancellationToken) is { } comments
                ? ApiResults.Ok(comments)
                : ApiResults.NotFound();
        })
        .WithSummary("List comments on a leave request")
        .WithDescription("Returns one page of comments, newest first, for everybody who can see the request: the employee, the manager or a delegate, and HR admins.");

        group.MapPost("/", async (
            Guid id,
            AddLeaveCommentRequest request,
            ClaimsPrincipal user,
            LeaveCommentService service,
            CancellationToken cancellationToken) =>
        {
            if (request.Text?.Trim() is not { Length: > 0 and <= LeaveComment.MaxTextLength } text)
            {
                return ApiResults.BadRequest(
                    $"A comment needs 1 to {LeaveComment.MaxTextLength} characters", "INVALID_COMMENT");
            }

            return await service.AddAsync(id, user.GetUserId(), user.GetRole(), text, cancellationToken) is { } comment
                ? ApiResults.Ok(comment)
                : ApiResults.NotFound();
        })
        .WithSummary("Comment on a leave request")
        .WithDescription("Adds a comment and notifies the others: the employee, the manager or HR when there is none, and who wrote before. The notification does not have the text. Comments stay, and nobody can change them.");
    }
}
