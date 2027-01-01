using System.Security.Claims;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Leave;

internal static class OvertimeEndpoints
{
    public static void MapOvertimeEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/overtime-requests").RequireAuthorization();

        group.MapGet("/", async (
            bool? toDecide,
            int? limit,
            string? cursor,
            ClaimsPrincipal user,
            OvertimeService service,
            CancellationToken cancellationToken) =>
        {
            if (!PageRequest.TryCreate(limit, cursor, out var page))
            {
                return ApiResults.InvalidPage();
            }

            return toDecide == true && user.IsRole(UserRole.Employee)
                ? ApiResults.Forbidden()
                : ApiResults.Ok(await service.ListAsync(
                    user.GetUserId(), user.GetRole(), toDecide == true, page, cancellationToken));
        })
        .WithSummary("List overtime")
        .WithDescription("Returns one page of the own requests for time off for overtime, newest first. With toDecide=true those that wait for the manager, or for an HR admin when the employee has no manager.");

        group.MapGet("/balance", async (ClaimsPrincipal user, OvertimeService service, CancellationToken cancellationToken) =>
            ApiResults.Ok(await service.GetBalanceAsync(user.GetUserId(), cancellationToken)))
        .WithSummary("Get time off for overtime")
        .WithDescription("Returns how many days off the signed-in user has for overtime, and until when they can be taken.");

        group.MapPost("/", async (
            CreateOvertimeRequest request,
            ClaimsPrincipal user,
            OvertimeService service,
            CancellationToken cancellationToken) =>
        {
            var result = await service.CreateAsync(user.GetUserId(), request, cancellationToken);
            return result.Status == LeaveOperationStatus.Success
                ? ApiResults.Created($"/api/overtime-requests/{result.Value!.Id}", result.Value)
                : ToErrorResult(result.Status, result.Message);
        })
        .WithSummary("Ask for time off for overtime")
        .WithDescription("For employees and managers: 0.5 or 1 day for work on one of the last 90 days. Each day can be asked for once.");

        group.MapPatch("/{id:guid}/cancel", async (
            Guid id,
            ClaimsPrincipal user,
            OvertimeService service,
            CancellationToken cancellationToken) =>
            ToResult(await service.CancelAsync(id, user.GetUserId(), cancellationToken)))
        .WithSummary("Cancel an overtime request")
        .WithDescription("Cancels an own request that nobody has decided yet.");

        group.MapPatch("/{id:guid}/approve", async (
            Guid id,
            ClaimsPrincipal user,
            OvertimeService service,
            CancellationToken cancellationToken) =>
            user.IsRole(UserRole.Employee)
                ? ApiResults.Forbidden()
                : ToResult(await service.ApproveAsync(id, user.GetUserId(), user.GetRole(), cancellationToken)))
        .WithSummary("Approve overtime")
        .WithDescription("By the manager of the employee, or by an HR admin when there is none. The employee gets the days as compensatory leave, which expires as many days later as the leave policy says.");

        group.MapPatch("/{id:guid}/reject", async (
            Guid id,
            RejectLeaveRequestRequest request,
            ClaimsPrincipal user,
            OvertimeService service,
            CancellationToken cancellationToken) =>
        {
            if (user.IsRole(UserRole.Employee))
            {
                return ApiResults.Forbidden();
            }

            return request.RejectionReason?.Trim() is { Length: >= 10 and <= LeaveRequest.MaxReasonLength } reason
                ? ToResult(await service.RejectAsync(id, user.GetUserId(), user.GetRole(), reason, cancellationToken))
                : ApiResults.BadRequest(
                    $"Rejection reason must have 10 to {LeaveRequest.MaxReasonLength} characters", "INVALID_REJECTION_REASON");
        })
        .WithSummary("Reject overtime")
        .WithDescription("By who may approve it, with a reason for the employee.");
    }

    private static IResult ToResult(LeaveOperationResult result)
    {
        return result.Status == LeaveOperationStatus.Success
            ? ApiResults.NoData()
            : ToErrorResult(result.Status, result.Message);
    }

    private static IResult ToErrorResult(LeaveOperationStatus status, string? message)
    {
        return status switch
        {
            LeaveOperationStatus.Forbidden => ApiResults.Forbidden(),
            LeaveOperationStatus.NotFound => ApiResults.NotFound(),
            LeaveOperationStatus.Conflict => ApiResults.Conflict(
                message!, message == OvertimeService.AlreadyAsked ? "DUPLICATE_REQUEST" : "INVALID_STATE"),
            _ => ApiResults.BadRequest(message!, "INVALID_OVERTIME")
        };
    }
}
