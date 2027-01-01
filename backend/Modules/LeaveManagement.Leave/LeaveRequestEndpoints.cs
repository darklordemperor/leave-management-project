using System.Security.Claims;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Leave;

internal static class LeaveRequestEndpoints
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
            if (!user.IsRole(UserRole.Employee))
            {
                return ApiResults.Forbidden();
            }

            var result = await leaveRequestService.CreateAsync(user.GetUserId(), request, cancellationToken);
            return result.Status == LeaveOperationStatus.Success
                ? ApiResults.Created($"/api/leave-requests/{result.Value!.Id}", result.Value)
                : ToErrorResult(result.Status, result.Message);
        })
        .WithSummary("Create a leave request")
        .WithDescription("Employee-only endpoint that enforces idempotency, overlap checks, leave balance checks, and the leave limit of the team, also for simultaneous requests.");

        group.MapGet("/", async (
            ClaimsPrincipal user,
            LeaveRequestService leaveRequestService,
            string? status,
            string? leaveType,
            DateOnly? dateFrom,
            DateOnly? dateTo,
            bool? cancellationRequested,
            int? limit,
            string? cursor,
            CancellationToken cancellationToken) =>
        {
            if (!PageRequest.TryCreate(limit, cursor, out var page))
            {
                return ApiResults.InvalidPage();
            }

            var result = await leaveRequestService.ListAsync(
                user.GetUserId(),
                user.GetRole(),
                status,
                leaveType,
                dateFrom,
                dateTo,
                cancellationRequested ?? false,
                page,
                cancellationToken);

            return ApiResults.Ok(result);
        })
        .WithSummary("List leave requests")
        .WithDescription("Returns one page of leave requests, newest first, scoped to the authenticated user role with optional status, leave type, and date filters. With cancellationRequested=true only approved leave that an employee asked to cancel.");

        group.MapGet("/{id:guid}", async (
            Guid id,
            ClaimsPrincipal user,
            LeaveRequestService leaveRequestService,
            CancellationToken cancellationToken) =>
        {
            var result = await leaveRequestService.GetAsync(id, user.GetUserId(), user.GetRole(), cancellationToken);
            return result is null ? ApiResults.NotFound() : ApiResults.Ok(result);
        })
        .WithSummary("Get a leave request")
        .WithDescription("Returns a leave request when the authenticated user is the owner, the owner's manager, or an HR admin.");

        group.MapPut("/{id:guid}", async (
            Guid id,
            UpdateLeaveRequestRequest request,
            ClaimsPrincipal user,
            LeaveRequestService leaveRequestService,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.Employee))
            {
                return ApiResults.Forbidden();
            }

            var result = await leaveRequestService.UpdateAsync(id, user.GetUserId(), request, cancellationToken);
            return result.Status == LeaveOperationStatus.Success
                ? ApiResults.Ok(result.Value)
                : ToErrorResult(result.Status, result.Message);
        })
        .WithSummary("Change a leave request")
        .WithDescription("Employee-only change of an own pending request, with the same checks as a new one. Returns 409 CONCURRENT_MODIFICATION when the request changed since the version that was sent.");

        group.MapPatch("/{id:guid}/cancel", async (
            Guid id,
            ClaimsPrincipal user,
            LeaveRequestService leaveRequestService,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.Employee))
            {
                return ApiResults.Forbidden();
            }

            var result = await leaveRequestService.CancelAsync(id, user.GetUserId(), cancellationToken);
            return ToNoContentResult(result);
        })
        .WithSummary("Cancel a leave request")
        .WithDescription("Employee-only transition from Pending to Cancelled that restores leave balance.");

        group.MapPatch("/{id:guid}/approve", async (
            Guid id,
            uint? version,
            ClaimsPrincipal user,
            LeaveRequestService leaveRequestService,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.Manager))
            {
                return ApiResults.Forbidden();
            }

            var result = await leaveRequestService.ApproveAsync(id, user.GetUserId(), version, cancellationToken);
            return ToNoContentResult(result);
        })
        .WithSummary("Approve a leave request")
        .WithDescription("Manager-only transition from Pending to Approved for employees managed by the authenticated manager. Returns 409 ATTACHMENT_REQUIRED when the leave policy wants a file for this sick leave and there is none. With the optional version it returns 409 when the employee changed the request meanwhile.");

        group.MapPatch("/{id:guid}/reject", async (
            Guid id,
            RejectLeaveRequestRequest request,
            ClaimsPrincipal user,
            LeaveRequestService leaveRequestService,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.Manager))
            {
                return ApiResults.Forbidden();
            }

            var reason = request.RejectionReason?.Trim() ?? string.Empty;
            if (reason.Length is < 10 or > LeaveRequest.MaxReasonLength)
            {
                return ApiResults.BadRequest(
                    $"Rejection reason must have 10 to {LeaveRequest.MaxReasonLength} characters", "INVALID_REJECTION_REASON");
            }

            var result = await leaveRequestService.RejectAsync(
                id,
                user.GetUserId(),
                reason,
                request.Version,
                cancellationToken);
            return ToNoContentResult(result);
        })
        .WithSummary("Reject a leave request")
        .WithDescription("Manager-only transition from Pending to Rejected. Requires a rejection reason, restores leave balance, and creates a notification. With the optional version it returns 409 when the employee changed the request meanwhile.");

        group.MapPatch("/{id:guid}/request-cancellation", async (
            Guid id,
            RequestCancellationRequest request,
            ClaimsPrincipal user,
            LeaveRequestService leaveRequestService,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.Employee))
            {
                return ApiResults.Forbidden();
            }

            var reason = request.Reason?.Trim() ?? string.Empty;
            if (reason.Length is 0 or > LeaveRequest.MaxReasonLength)
            {
                return ApiResults.BadRequest(LeaveRequestService.InvalidReason, "INVALID_REASON");
            }

            return ToNoContentResult(
                await leaveRequestService.RequestCancellationAsync(id, user.GetUserId(), reason, cancellationToken));
        })
        .WithSummary("Ask to cancel approved leave")
        .WithDescription("Employee-only. Asks the manager to cancel own approved leave that has not started. The leave stays approved until the manager agrees. Returns 409 when it has started, was asked already, or there is no manager.");

        group.MapPatch("/{id:guid}/cancellation/approve", async (
            Guid id,
            uint? version,
            ClaimsPrincipal user,
            LeaveRequestService leaveRequestService,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.Manager))
            {
                return ApiResults.Forbidden();
            }

            return ToNoContentResult(
                await leaveRequestService.ApproveCancellationAsync(id, user.GetUserId(), version, cancellationToken));
        })
        .WithSummary("Agree to cancel approved leave")
        .WithDescription("Manager-only transition from Approved to Cancelled after the employee asked for it. Restores leave balance. Returns 409 when nobody asked or the leave has started. With the optional version it returns 409 when the request changed meanwhile.");

        group.MapPatch("/{id:guid}/cancellation/decline", async (
            Guid id,
            uint? version,
            ClaimsPrincipal user,
            LeaveRequestService leaveRequestService,
            CancellationToken cancellationToken) =>
        {
            if (!user.IsRole(UserRole.Manager))
            {
                return ApiResults.Forbidden();
            }

            return ToNoContentResult(
                await leaveRequestService.DeclineCancellationAsync(id, user.GetUserId(), version, cancellationToken));
        })
        .WithSummary("Decline to cancel approved leave")
        .WithDescription("Manager-only. The leave stays approved and the employee may ask again. With the optional version it returns 409 when the request changed meanwhile.");

        return group;
    }

    private static IResult ToNoContentResult(LeaveOperationResult result)
    {
        return result.Status == LeaveOperationStatus.Success
            ? ApiResults.NoData()
            : ToErrorResult(result.Status, result.Message);
    }

    private static IResult ToErrorResult(LeaveOperationStatus status, string? reason)
    {
        var message = reason ?? "Leave request operation failed";
        return status switch
        {
            LeaveOperationStatus.Conflict => ApiResults.Conflict(message, ToErrorCode(message)),
            LeaveOperationStatus.Unprocessable => ApiResults.Unprocessable(message, ToErrorCode(message)),
            LeaveOperationStatus.Forbidden => ApiResults.Forbidden(),
            LeaveOperationStatus.NotFound => ApiResults.NotFound(),
            _ => ApiResults.BadRequest(message, ToErrorCode(message))
        };
    }

    private static string ToErrorCode(string message)
    {
        return message switch
        {
            "Duplicate request for same leave period" => "DUPLICATE_REQUEST",
            "Overlapping request exists" => "OVERLAPPING_REQUEST",
            "Insufficient leave balance" => "INSUFFICIENT_BALANCE",
            "Concurrent modification, please retry" => "CONCURRENT_MODIFICATION",
            "Request cannot be updated in current state" => "INVALID_STATE",
            "Request cannot be cancelled in current state" => "INVALID_STATE",
            "Request cannot be approved in current state" => "INVALID_STATE",
            "Request cannot be rejected in current state" => "INVALID_STATE",
            LeaveRequestService.InvalidLeaveType => "INVALID_LEAVE_TYPE",
            "End date must be on or after start date" => "INVALID_DATE_RANGE",
            _ when message.StartsWith(LeaveRequestService.TeamDayFull, StringComparison.Ordinal) => "TEAM_DAY_FULL",
            _ when message.EndsWith(LeaveRequestService.NoticeTooShort, StringComparison.Ordinal) => "NOTICE_TOO_SHORT",
            LeaveRequestService.AttachmentRequired => "ATTACHMENT_REQUIRED",
            LeaveRequestService.NotApproved or LeaveRequestService.NoCancellation => "INVALID_STATE",
            LeaveRequestService.CancellationPending => "CANCELLATION_PENDING",
            LeaveRequestService.LeaveStarted => "LEAVE_STARTED",
            LeaveRequestService.NoManager => "NO_MANAGER",
            _ when message == LeaveRequestService.InvalidReason => "INVALID_REASON",
            _ => "LEAVE_REQUEST_ERROR"
        };
    }
}
