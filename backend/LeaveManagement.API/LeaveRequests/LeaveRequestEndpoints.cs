using System.Security.Claims;
using LeaveManagement.API.Domain.Enums;
using LeaveManagement.API.LeaveRequests.Contracts;

namespace LeaveManagement.API.LeaveRequests;

public static class LeaveRequestEndpoints
{
    public static RouteGroupBuilder MapLeaveRequestEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/leave-requests").RequireAuthorization();

        group.MapPost("/", async (
            CreateLeaveRequestRequest request,
            ClaimsPrincipal user,
            LeaveRequestService leaveRequestService,
            CancellationToken cancellationToken) =>
        {
            if (!IsRole(user, UserRole.Employee))
            {
                return Results.Forbid();
            }

            var result = await leaveRequestService.CreateAsync(GetUserId(user), request, cancellationToken);
            return ToCreateResult(result);
        });

        group.MapGet("/", async (
            ClaimsPrincipal user,
            LeaveRequestService leaveRequestService,
            string? status,
            string? leaveType,
            DateOnly? dateFrom,
            DateOnly? dateTo,
            CancellationToken cancellationToken) =>
        {
            var result = await leaveRequestService.ListAsync(
                GetUserId(user),
                GetRole(user),
                status,
                leaveType,
                dateFrom,
                dateTo,
                cancellationToken);

            return Results.Ok(result);
        });

        group.MapGet("/{id:guid}", async (
            Guid id,
            ClaimsPrincipal user,
            LeaveRequestService leaveRequestService,
            CancellationToken cancellationToken) =>
        {
            var result = await leaveRequestService.GetAsync(id, GetUserId(user), GetRole(user), cancellationToken);
            return result is null ? Results.NotFound() : Results.Ok(result);
        });

        group.MapPatch("/{id:guid}/cancel", async (
            Guid id,
            ClaimsPrincipal user,
            LeaveRequestService leaveRequestService,
            CancellationToken cancellationToken) =>
        {
            if (!IsRole(user, UserRole.Employee))
            {
                return Results.Forbid();
            }

            var result = await leaveRequestService.CancelAsync(id, GetUserId(user), cancellationToken);
            return ToNoContentResult(result);
        });

        group.MapPatch("/{id:guid}/approve", async (
            Guid id,
            ClaimsPrincipal user,
            LeaveRequestService leaveRequestService,
            CancellationToken cancellationToken) =>
        {
            if (!IsRole(user, UserRole.Manager))
            {
                return Results.Forbid();
            }

            var result = await leaveRequestService.ApproveAsync(id, GetUserId(user), cancellationToken);
            return ToNoContentResult(result);
        });

        group.MapPatch("/{id:guid}/reject", async (
            Guid id,
            RejectLeaveRequestRequest request,
            ClaimsPrincipal user,
            LeaveRequestService leaveRequestService,
            CancellationToken cancellationToken) =>
        {
            if (!IsRole(user, UserRole.Manager))
            {
                return Results.Forbid();
            }

            if (string.IsNullOrWhiteSpace(request.RejectionReason) || request.RejectionReason.Trim().Length < 10)
            {
                return Results.BadRequest("Rejection reason must be at least 10 characters");
            }

            var result = await leaveRequestService.RejectAsync(id, GetUserId(user), request.RejectionReason.Trim(), cancellationToken);
            return ToNoContentResult(result);
        });

        return group;
    }

    private static IResult ToCreateResult(LeaveOperationResult<LeaveRequestResponse> result)
    {
        return result.Status switch
        {
            LeaveOperationStatus.Success => Results.Created($"/api/leave-requests/{result.Value!.Id}", result.Value),
            LeaveOperationStatus.Conflict => Results.Text(result.Message, statusCode: StatusCodes.Status409Conflict),
            LeaveOperationStatus.Unprocessable => Results.Text(result.Message, statusCode: StatusCodes.Status422UnprocessableEntity),
            LeaveOperationStatus.Forbidden => Results.Forbid(),
            LeaveOperationStatus.NotFound => Results.NotFound(),
            _ => Results.BadRequest(result.Message)
        };
    }

    private static IResult ToNoContentResult(LeaveOperationResult result)
    {
        return result.Status switch
        {
            LeaveOperationStatus.Success => Results.NoContent(),
            LeaveOperationStatus.Conflict => Results.Text(result.Message, statusCode: StatusCodes.Status409Conflict),
            LeaveOperationStatus.Forbidden => Results.Forbid(),
            LeaveOperationStatus.NotFound => Results.NotFound(),
            _ => Results.BadRequest(result.Message)
        };
    }

    private static Guid GetUserId(ClaimsPrincipal user)
    {
        var id = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        return Guid.Parse(id!);
    }

    private static UserRole GetRole(ClaimsPrincipal user)
    {
        return Enum.Parse<UserRole>(user.FindFirstValue("role")!, ignoreCase: true);
    }

    private static bool IsRole(ClaimsPrincipal user, UserRole role)
    {
        return string.Equals(user.FindFirstValue("role"), role.ToString(), StringComparison.OrdinalIgnoreCase);
    }
}
