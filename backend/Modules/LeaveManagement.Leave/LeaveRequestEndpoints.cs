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
            var isHr = user.IsRole(UserRole.HRAdmin);
            if (isHr && request.EmployeeId is null)
            {
                return ApiResults.BadRequest("Choose the employee who is away", "EMPLOYEE_REQUIRED");
            }

            if (!isHr && request.EmployeeId is { } employeeId && employeeId != user.GetUserId())
            {
                return ApiResults.Forbidden();
            }

            var result = await leaveRequestService.CreateAsync(
                request.EmployeeId ?? user.GetUserId(), request, isHr ? user.GetUserId() : null, cancellationToken);
            return result.Status == LeaveOperationStatus.Success
                ? ApiResults.Created($"/api/leave-requests/{result.Value!.Id}", result.Value)
                : ToErrorResult(result.Status, result.Message);
        })
        .WithSummary("Create a leave request")
        .WithDescription("For employees and managers: enforces idempotency, overlap checks, leave balance checks, days on which HR allows no leave (409 LEAVE_BLOCKED), and the leave limit of the team, also for simultaneous requests. An HR admin sends employeeId to enter leave for somebody: it is approved at once, without the notice and the limit of the team.");

        group.MapGet("/", async (
            ClaimsPrincipal user,
            LeaveRequestService leaveRequestService,
            string? status,
            string? leaveType,
            DateOnly? dateFrom,
            DateOnly? dateTo,
            bool? cancellationRequested,
            bool? own,
            bool? withoutManager,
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
                own == true ? LeaveRequestScope.Own
                    : withoutManager == true ? LeaveRequestScope.WithoutManager
                    : LeaveRequestScope.Default,
                page,
                cancellationToken);

            return ApiResults.Ok(result);
        })
        .WithSummary("List leave requests")
        .WithDescription("Returns one page of leave requests, newest first, scoped to the authenticated user role with optional status, leave type, and date filters. With cancellationRequested=true only approved leave that an employee asked to cancel. With own=true a manager gets the own requests instead of those of the team, and with withoutManager=true an HR admin only those HR decides about: of people without a manager, and long leave that the manager approved.");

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
            if (user.IsRole(UserRole.HRAdmin))
            {
                return ApiResults.Forbidden();
            }

            var result = await leaveRequestService.UpdateAsync(id, user.GetUserId(), request, cancellationToken);
            return result.Status == LeaveOperationStatus.Success
                ? ApiResults.Ok(result.Value)
                : ToErrorResult(result.Status, result.Message);
        })
        .WithSummary("Change a leave request")
        .WithDescription("Change of an own pending request, with the same checks as a new one. Returns 409 CONCURRENT_MODIFICATION when the request changed since the version that was sent.");

        group.MapPatch("/{id:guid}/cancel", async (
            Guid id,
            ClaimsPrincipal user,
            LeaveRequestService leaveRequestService,
            CancellationToken cancellationToken) =>
        {
            var result = user.IsRole(UserRole.HRAdmin)
                ? await leaveRequestService.CancelRecordedAsync(id, user.GetUserId(), cancellationToken)
                : await leaveRequestService.CancelAsync(id, user.GetUserId(), cancellationToken);
            return ToNoContentResult(result);
        })
        .WithSummary("Cancel a leave request")
        .WithDescription("Cancels an own pending request and restores the leave balance. An HR admin cancels approved leave that HR entered, also when it has started.");

        group.MapPatch("/{id:guid}/approve", async (
            Guid id,
            uint? version,
            ClaimsPrincipal user,
            LeaveRequestService leaveRequestService,
            CancellationToken cancellationToken) =>
        {
            if (user.IsRole(UserRole.Employee))
            {
                return ApiResults.Forbidden();
            }

            var result = await leaveRequestService.ApproveAsync(id, user.GetUserId(), user.GetRole(), version, cancellationToken);
            return ToNoContentResult(result);
        })
        .WithSummary("Approve a leave request")
        .WithDescription("Transition from Pending to Approved by the manager of the employee, or by an HR admin when there is no manager, as for managers themselves. Long leave stays pending after the manager when the leave policy wants HR to approve it too (managerApprovedAt), and then an HR admin approves or rejects it. Returns 409 ATTACHMENT_REQUIRED when the leave policy wants a file for this sick leave and there is none. With the optional version it returns 409 when the employee changed the request meanwhile.");

        group.MapPost("/approve", async (
            ApproveLeaveRequestsRequest request,
            ClaimsPrincipal user,
            LeaveRequestService leaveRequestService,
            CancellationToken cancellationToken) =>
        {
            if (user.IsRole(UserRole.Employee))
            {
                return ApiResults.Forbidden();
            }

            if (request.Requests is not { Count: > 0 and <= ApproveLeaveRequestsRequest.MaxRequests })
            {
                return ApiResults.BadRequest(
                    $"Choose 1 to {ApproveLeaveRequestsRequest.MaxRequests} requests", "INVALID_SELECTION");
            }

            var results = await leaveRequestService.ApproveManyAsync(
                request.Requests, user.GetUserId(), user.GetRole(), cancellationToken);
            return ApiResults.Ok(results.Select(ToApprovalResult).ToList());
        })
        .WithSummary("Approve several leave requests")
        .WithDescription("Approves up to 100 requests with the same checks as a single approval, each with its version. Always answers 200 with a result for each: one that is refused does not stop the others.");

        group.MapPatch("/{id:guid}/reject", async (
            Guid id,
            RejectLeaveRequestRequest request,
            ClaimsPrincipal user,
            LeaveRequestService leaveRequestService,
            CancellationToken cancellationToken) =>
        {
            if (user.IsRole(UserRole.Employee))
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
                user.GetRole(),
                reason,
                request.Version,
                cancellationToken);
            return ToNoContentResult(result);
        })
        .WithSummary("Reject a leave request")
        .WithDescription("Transition from Pending to Rejected by who may approve. Requires a rejection reason, restores leave balance, and creates a notification. With the optional version it returns 409 when the employee changed the request meanwhile.");

        group.MapPatch("/{id:guid}/request-cancellation", async (
            Guid id,
            RequestCancellationRequest request,
            ClaimsPrincipal user,
            LeaveRequestService leaveRequestService,
            CancellationToken cancellationToken) =>
        {
            if (user.IsRole(UserRole.HRAdmin))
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
        .WithDescription("Asks the manager, or HR when there is none, to cancel own approved leave that has not started. The leave stays approved until they agree. Returns 409 when it has started or was asked already.");

        group.MapPatch("/{id:guid}/cancellation/approve", async (
            Guid id,
            uint? version,
            ClaimsPrincipal user,
            LeaveRequestService leaveRequestService,
            CancellationToken cancellationToken) =>
        {
            if (user.IsRole(UserRole.Employee))
            {
                return ApiResults.Forbidden();
            }

            return ToNoContentResult(
                await leaveRequestService.ApproveCancellationAsync(
                    id, user.GetUserId(), user.GetRole(), version, cancellationToken));
        })
        .WithSummary("Agree to cancel approved leave")
        .WithDescription("Transition from Approved to Cancelled by who may approve, after the employee asked for it. Restores leave balance. Returns 409 when nobody asked or the leave has started. With the optional version it returns 409 when the request changed meanwhile.");

        group.MapPatch("/{id:guid}/cancellation/decline", async (
            Guid id,
            uint? version,
            ClaimsPrincipal user,
            LeaveRequestService leaveRequestService,
            CancellationToken cancellationToken) =>
        {
            if (user.IsRole(UserRole.Employee))
            {
                return ApiResults.Forbidden();
            }

            return ToNoContentResult(
                await leaveRequestService.DeclineCancellationAsync(
                    id, user.GetUserId(), user.GetRole(), version, cancellationToken));
        })
        .WithSummary("Decline to cancel approved leave")
        .WithDescription("For who may approve. The leave stays approved and the employee may ask again. With the optional version it returns 409 when the request changed meanwhile.");

        return group;
    }

    private static IResult ToNoContentResult(LeaveOperationResult result)
    {
        return result.Status == LeaveOperationStatus.Success
            ? ApiResults.NoData()
            : ToErrorResult(result.Status, result.Message);
    }

    private static ApproveLeaveRequestResult ToApprovalResult((Guid Id, LeaveOperationResult Result) approval)
    {
        var (id, result) = approval;
        return result.Status switch
        {
            LeaveOperationStatus.Success => new ApproveLeaveRequestResult(id, true, null, null),
            LeaveOperationStatus.Forbidden => new ApproveLeaveRequestResult(id, false, "Forbidden", "FORBIDDEN"),
            LeaveOperationStatus.NotFound => new ApproveLeaveRequestResult(id, false, "Resource not found", "NOT_FOUND"),
            _ => new ApproveLeaveRequestResult(id, false, result.Message, ToErrorCode(result.Message ?? string.Empty))
        };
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
            _ when message.StartsWith(LeaveRequestService.LeaveBlocked, StringComparison.Ordinal) => "LEAVE_BLOCKED",
            _ when message.EndsWith(LeaveRequestService.NoticeTooShort, StringComparison.Ordinal) => "NOTICE_TOO_SHORT",
            LeaveRequestService.AttachmentRequired => "ATTACHMENT_REQUIRED",
            LeaveRequestService.NotApproved or LeaveRequestService.NoCancellation => "INVALID_STATE",
            LeaveRequestService.CancellationPending => "CANCELLATION_PENDING",
            LeaveRequestService.LeaveStarted => "LEAVE_STARTED",
            LeaveRequestService.AfterLastDay => "AFTER_LAST_WORKING_DAY",
            LeaveRequestService.NotRecorded => "NOT_RECORDED_BY_HR",
            LeaveRequestService.WaitsForHr => "WAITING_FOR_HR",
            _ when message == LeaveRequestService.InvalidReason => "INVALID_REASON",
            _ => "LEAVE_REQUEST_ERROR"
        };
    }
}
