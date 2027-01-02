using System.Security.Claims;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Leave;

internal static class LeaveDraftEndpoints
{
    public static void MapLeaveDraftEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/leave-drafts").RequireAuthorization();

        group.MapGet("/", async (ClaimsPrincipal user, LeaveDraftService drafts, CancellationToken cancellationToken) =>
            ApiResults.Ok(await drafts.ListAsync(user.GetUserId(), cancellationToken)))
        .WithSummary("List the own drafts")
        .WithDescription("Returns the leave requests that the signed-in user did not send yet, the one that changed last first. Nobody else sees them.");

        group.MapPost("/", async (
            SaveLeaveDraftRequest request,
            ClaimsPrincipal user,
            LeaveDraftService drafts,
            CancellationToken cancellationToken) =>
        {
            var result = await drafts.CreateAsync(user.GetUserId(), request, cancellationToken);
            return result.Status == LeaveOperationStatus.Success
                ? ApiResults.Created($"/api/leave-drafts/{result.Value!.Id}", result.Value)
                : ToErrorResult(result);
        })
        .WithSummary("Save a draft")
        .WithDescription("For employees and managers: keeps a leave request for later. It takes no days, and only its length is checked. There can be 10. To send it, create a leave request with its id as draftId, which also deletes the draft.");

        group.MapPut("/{id:guid}", async (
            Guid id,
            SaveLeaveDraftRequest request,
            ClaimsPrincipal user,
            LeaveDraftService drafts,
            CancellationToken cancellationToken) =>
        {
            var result = await drafts.UpdateAsync(user.GetUserId(), id, request, cancellationToken);
            return result.Status == LeaveOperationStatus.Success ? ApiResults.Ok(result.Value) : ToErrorResult(result);
        })
        .WithSummary("Change a draft")
        .WithDescription("Replaces everything in an own draft.");

        group.MapDelete("/{id:guid}", async (
            Guid id,
            ClaimsPrincipal user,
            LeaveDraftService drafts,
            CancellationToken cancellationToken) =>
            await drafts.DeleteAsync(user.GetUserId(), id, cancellationToken) ? ApiResults.NoData() : ApiResults.NotFound())
        .WithSummary("Delete a draft")
        .WithDescription("Deletes an own draft.");
    }

    private static IResult ToErrorResult(LeaveOperationResult<LeaveDraftResponse> result)
    {
        return result.Status switch
        {
            LeaveOperationStatus.Forbidden => ApiResults.Forbidden(),
            LeaveOperationStatus.NotFound => ApiResults.NotFound(),
            _ => ApiResults.BadRequest(result.Message!, result.Message == LeaveDraftService.TooMany ? "TOO_MANY_DRAFTS" : "INVALID_DRAFT")
        };
    }
}
