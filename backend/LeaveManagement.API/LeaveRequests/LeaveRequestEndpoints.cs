using System.Security.Claims;
using LeaveManagement.API.Api;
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
                return ApiResults.Forbidden();
            }

            var result = await leaveRequestService.CreateAsync(GetUserId(user), request, cancellationToken);
            return ToCreateResult(result);
        })
        .WithSummary("Create a leave request")
        .WithDescription("Employee-only endpoint that enforces idempotency, overlap checks, leave balance checks, and optimistic balance deduction.");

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

            return ApiResults.Ok(result);
        })
        .WithSummary("List leave requests")
        .WithDescription("Returns leave requests scoped to the authenticated user role with optional status, leave type, and date filters.");

        group.MapGet("/{id:guid}", async (
            Guid id,
            ClaimsPrincipal user,
            LeaveRequestService leaveRequestService,
            CancellationToken cancellationToken) =>
        {
            var result = await leaveRequestService.GetAsync(id, GetUserId(user), GetRole(user), cancellationToken);
            return result is null ? ApiResults.NotFound() : ApiResults.Ok(result);
        })
        .WithSummary("Get a leave request")
        .WithDescription("Returns a leave request when the authenticated user is the owner, the owner's manager, or an HR admin.");

        group.MapPatch("/{id:guid}/cancel", async (
            Guid id,
            ClaimsPrincipal user,
            LeaveRequestService leaveRequestService,
            CancellationToken cancellationToken) =>
        {
            if (!IsRole(user, UserRole.Employee))
            {
                return ApiResults.Forbidden();
            }

            var result = await leaveRequestService.CancelAsync(id, GetUserId(user), cancellationToken);
            return ToNoContentResult(result);
        })
        .WithSummary("Cancel a leave request")
        .WithDescription("Employee-only transition from Pending to Cancelled that restores leave balance.");

        group.MapPatch("/{id:guid}/approve", async (
            Guid id,
            ClaimsPrincipal user,
            LeaveRequestService leaveRequestService,
            CancellationToken cancellationToken) =>
        {
            if (!IsRole(user, UserRole.Manager))
            {
                return ApiResults.Forbidden();
            }

            var result = await leaveRequestService.ApproveAsync(id, GetUserId(user), cancellationToken);
            return ToNoContentResult(result);
        })
        .WithSummary("Approve a leave request")
        .WithDescription("Manager-only transition from Pending to Approved for employees managed by the authenticated manager.");

        group.MapPatch("/{id:guid}/reject", async (
            Guid id,
            RejectLeaveRequestRequest request,
            ClaimsPrincipal user,
            LeaveRequestService leaveRequestService,
            CancellationToken cancellationToken) =>
        {
            if (!IsRole(user, UserRole.Manager))
            {
                return ApiResults.Forbidden();
            }

            if (string.IsNullOrWhiteSpace(request.RejectionReason) || request.RejectionReason.Trim().Length < 10)
            {
                return ApiResults.BadRequest("Rejection reason must be at least 10 characters", "INVALID_REJECTION_REASON");
            }

            var result = await leaveRequestService.RejectAsync(id, GetUserId(user), request.RejectionReason.Trim(), cancellationToken);
            return ToNoContentResult(result);
        })
        .WithSummary("Reject a leave request")
        .WithDescription("Manager-only transition from Pending to Rejected. Requires a rejection reason, restores leave balance, and creates a notification.");

        return group;
    }

    private static IResult ToCreateResult(LeaveOperationResult<LeaveRequestResponse> result)
    {
        return result.Status switch
        {
            LeaveOperationStatus.Success => ApiResults.Created($"/api/leave-requests/{result.Value!.Id}", result.Value),
            LeaveOperationStatus.Conflict => ApiResults.Conflict(GetMessage(result), ToErrorCode(GetMessage(result))),
            LeaveOperationStatus.Unprocessable => ApiResults.Unprocessable(GetMessage(result), ToErrorCode(GetMessage(result))),
            LeaveOperationStatus.Forbidden => ApiResults.Forbidden(),
            LeaveOperationStatus.NotFound => ApiResults.NotFound(),
            _ => ApiResults.BadRequest(GetMessage(result), ToErrorCode(GetMessage(result)))
        };
    }

    private static IResult ToNoContentResult(LeaveOperationResult result)
    {
        return result.Status switch
        {
            LeaveOperationStatus.Success => ApiResults.NoData(),
            LeaveOperationStatus.Conflict => ApiResults.Conflict(GetMessage(result), ToErrorCode(GetMessage(result))),
            LeaveOperationStatus.Forbidden => ApiResults.Forbidden(),
            LeaveOperationStatus.NotFound => ApiResults.NotFound(),
            _ => ApiResults.BadRequest(GetMessage(result), ToErrorCode(GetMessage(result)))
        };
    }

    private static string GetMessage(LeaveOperationResult result)
    {
        return result.Message ?? "Leave request operation failed";
    }

    private static string GetMessage(LeaveOperationResult<LeaveRequestResponse> result)
    {
        return result.Message ?? "Leave request operation failed";
    }

    private static string ToErrorCode(string message)
    {
        return message switch
        {
            "Duplicate request for same leave period" => "DUPLICATE_REQUEST",
            "Overlapping request exists" => "OVERLAPPING_REQUEST",
            "Insufficient leave balance" => "INSUFFICIENT_BALANCE",
            "Concurrent modification, please retry" => "CONCURRENT_MODIFICATION",
            "Request cannot be cancelled in current state" => "INVALID_STATE",
            "Request cannot be approved in current state" => "INVALID_STATE",
            "Request cannot be rejected in current state" => "INVALID_STATE",
            "Invalid leave type" => "INVALID_LEAVE_TYPE",
            "End date must be on or after start date" => "INVALID_DATE_RANGE",
            _ => "LEAVE_REQUEST_ERROR"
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
