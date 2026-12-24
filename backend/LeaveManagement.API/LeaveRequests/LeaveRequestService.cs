using System.Security.Cryptography;
using System.Text;
using LeaveManagement.API.Api;
using LeaveManagement.API.Data;
using LeaveManagement.API.Domain.Entities;
using LeaveManagement.API.Domain.Enums;
using LeaveManagement.API.Hubs;
using LeaveManagement.API.LeaveRequests.Contracts;
using LeaveManagement.API.Notifications;
using LeaveManagement.API.Observability;
using Microsoft.AspNetCore.SignalR;

namespace LeaveManagement.API.LeaveRequests;

public sealed class LeaveRequestService(
    ILeaveRequestRepository repository,
    ITransactionRunner transactions,
    IConfiguration configuration,
    LeaveMetrics metrics,
    IHubContext<NotificationHub> hubContext)
{
    private const string ChangedMeanwhile = "Concurrent modification, please retry";

    public async Task<LeaveOperationResult<LeaveRequestResponse>> CreateAsync(
        Guid employeeId,
        CreateLeaveRequestRequest request,
        CancellationToken cancellationToken)
    {
        if (CheckPeriod(request.LeaveType, request.StartDate, request.EndDate, out var leaveType) is { } invalid)
        {
            return invalid;
        }

        var result = await transactions.RunAsync(async token =>
        {
            // The lock makes simultaneous requests of one employee wait here, so the checks below stay true
            var profile = await repository.LockEmployeeProfileAsync(employeeId, token);
            if (profile is null)
            {
                return LeaveOperationResult<LeaveRequestResponse>.Forbidden();
            }

            var idempotencyKey = CreateIdempotencyKey(employeeId, leaveType, request.StartDate, request.EndDate);
            if (await FindConflictAsync(employeeId, idempotencyKey, request.StartDate, request.EndDate, null, token) is { } conflict)
            {
                return conflict;
            }

            if (!profile.TryTakeLeave(leaveType, LeaveRequest.CountDays(request.StartDate, request.EndDate)))
            {
                return LeaveOperationResult<LeaveRequestResponse>.Unprocessable("Insufficient leave balance");
            }

            var now = DateTime.UtcNow;
            var leaveRequest = new LeaveRequest
            {
                Id = Guid.NewGuid(),
                EmployeeId = employeeId,
                LeaveType = leaveType,
                StartDate = request.StartDate,
                EndDate = request.EndDate,
                Reason = request.Reason,
                Status = LeaveRequestStatus.Pending,
                IdempotencyKey = idempotencyKey,
                CreatedAt = now,
                UpdatedAt = now,
                ExpiresAt = now.AddDays(GetExpiryDays())
            };

            repository.AddLeaveRequest(leaveRequest);
            AddActivityLog(
                employeeId,
                ActivityAction.LeaveRequested,
                $"Employee submitted {leaveType} leave from {request.StartDate:yyyy-MM-dd} to {request.EndDate:yyyy-MM-dd}.",
                leaveRequest.Id,
                now);

            await repository.SaveChangesAsync(token);
            return LeaveOperationResult<LeaveRequestResponse>.Success(ToResponse(leaveRequest));
        }, cancellationToken);

        metrics.Operation("create", result.Status);
        return result;
    }

    public async Task<LeaveOperationResult<LeaveRequestResponse>> UpdateAsync(
        Guid id,
        Guid employeeId,
        UpdateLeaveRequestRequest request,
        CancellationToken cancellationToken)
    {
        if (CheckPeriod(request.LeaveType, request.StartDate, request.EndDate, out var leaveType) is { } invalid)
        {
            return invalid;
        }

        var result = await transactions.RunAsync(async token =>
        {
            var profile = await repository.LockEmployeeProfileAsync(employeeId, token);
            var leaveRequest = await repository.LockLeaveRequestAsync(id, token);
            if (leaveRequest is null)
            {
                return LeaveOperationResult<LeaveRequestResponse>.NotFound();
            }

            if (profile is null || leaveRequest.EmployeeId != employeeId)
            {
                return LeaveOperationResult<LeaveRequestResponse>.Forbidden();
            }

            if (leaveRequest.Status != LeaveRequestStatus.Pending)
            {
                return LeaveOperationResult<LeaveRequestResponse>.Conflict("Request cannot be updated in current state");
            }

            if (leaveRequest.Version != request.Version)
            {
                return LeaveOperationResult<LeaveRequestResponse>.Conflict(ChangedMeanwhile);
            }

            var idempotencyKey = CreateIdempotencyKey(employeeId, leaveType, request.StartDate, request.EndDate);
            if (await FindConflictAsync(employeeId, idempotencyKey, request.StartDate, request.EndDate, id, token) is { } conflict)
            {
                return conflict;
            }

            profile.GiveLeaveBack(leaveRequest.LeaveType, leaveRequest.Days);
            if (!profile.TryTakeLeave(leaveType, LeaveRequest.CountDays(request.StartDate, request.EndDate)))
            {
                return LeaveOperationResult<LeaveRequestResponse>.Unprocessable("Insufficient leave balance");
            }

            var now = DateTime.UtcNow;
            leaveRequest.LeaveType = leaveType;
            leaveRequest.StartDate = request.StartDate;
            leaveRequest.EndDate = request.EndDate;
            leaveRequest.Reason = request.Reason;
            leaveRequest.IdempotencyKey = idempotencyKey;
            leaveRequest.UpdatedAt = now;
            AddActivityLog(
                employeeId,
                ActivityAction.LeaveUpdated,
                $"Employee changed the request to {leaveType} leave from {request.StartDate:yyyy-MM-dd} to {request.EndDate:yyyy-MM-dd}.",
                leaveRequest.Id,
                now);

            await repository.SaveChangesAsync(token);
            return LeaveOperationResult<LeaveRequestResponse>.Success(ToResponse(leaveRequest));
        }, cancellationToken);

        metrics.Operation("update", result.Status);
        return result;
    }

    public async Task<Page<LeaveRequestResponse>> ListAsync(
        Guid requesterId,
        UserRole role,
        string? status,
        string? leaveType,
        DateOnly? dateFrom,
        DateOnly? dateTo,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var parsedStatus = Enum.TryParse<LeaveRequestStatus>(status, ignoreCase: true, out var leaveStatus)
            ? leaveStatus
            : (LeaveRequestStatus?)null;
        var parsedLeaveType = Enum.TryParse<LeaveType>(leaveType, ignoreCase: true, out var leaveTypeFilter)
            ? leaveTypeFilter
            : (LeaveType?)null;

        var requests = await repository.ListScopedAsync(
            requesterId,
            role,
            parsedStatus,
            parsedLeaveType,
            dateFrom,
            dateTo,
            page,
            cancellationToken);

        return Page<LeaveRequestResponse>.From(
            [.. requests.Select(ToResponse)], page.Limit, request => new PageCursor(request.CreatedAt, request.Id));
    }

    public async Task<LeaveRequestResponse?> GetAsync(
        Guid id,
        Guid requesterId,
        UserRole role,
        CancellationToken cancellationToken)
    {
        var leaveRequest = await repository.FindLeaveRequestAsync(id, cancellationToken);
        if (leaveRequest is null)
        {
            return null;
        }

        if (!await CanViewAsync(leaveRequest.EmployeeId, requesterId, role, cancellationToken))
        {
            return null;
        }

        return ToResponse(leaveRequest);
    }

    public async Task<LeaveOperationResult> CancelAsync(Guid id, Guid employeeId, CancellationToken cancellationToken)
    {
        var result = await transactions.RunAsync(async token =>
        {
            var profile = await repository.LockEmployeeProfileAsync(employeeId, token);
            var leaveRequest = await repository.LockLeaveRequestAsync(id, token);
            if (leaveRequest is null)
            {
                return LeaveOperationResult.NotFound();
            }

            if (profile is null || leaveRequest.EmployeeId != employeeId)
            {
                return LeaveOperationResult.Forbidden();
            }

            if (leaveRequest.Status != LeaveRequestStatus.Pending)
            {
                return LeaveOperationResult.Conflict("Request cannot be cancelled in current state");
            }

            profile.GiveLeaveBack(leaveRequest.LeaveType, leaveRequest.Days);
            leaveRequest.Status = LeaveRequestStatus.Cancelled;
            leaveRequest.UpdatedAt = DateTime.UtcNow;

            await repository.SaveChangesAsync(token);
            return LeaveOperationResult.Success();
        }, cancellationToken);

        metrics.Operation("cancel", result.Status);
        return result;
    }

    /// <summary>Approves the version the manager looked at, or without one whatever the request says now.</summary>
    public Task<LeaveOperationResult> ApproveAsync(Guid id, Guid managerId, uint? version, CancellationToken cancellationToken)
    {
        return DecideAsync("approve", id, managerId, version, "Request cannot be approved in current state", (_, leaveRequest, now) =>
        {
            leaveRequest.Status = LeaveRequestStatus.Approved;
            AddActivityLog(
                managerId,
                ActivityAction.LeaveApproved,
                $"Manager approved leave request from {leaveRequest.StartDate:yyyy-MM-dd} to {leaveRequest.EndDate:yyyy-MM-dd}.",
                leaveRequest.Id,
                now);
            return NewNotification(
                leaveRequest,
                NotificationType.RequestApproved,
                $"Your leave request from {leaveRequest.StartDate:yyyy-MM-dd} to {leaveRequest.EndDate:yyyy-MM-dd} has been approved.",
                now);
        }, cancellationToken);
    }

    /// <summary>Rejects the version the manager looked at, or without one whatever the request says now.</summary>
    public Task<LeaveOperationResult> RejectAsync(
        Guid id,
        Guid managerId,
        string rejectionReason,
        uint? version,
        CancellationToken cancellationToken)
    {
        return DecideAsync("reject", id, managerId, version, "Request cannot be rejected in current state", (profile, leaveRequest, now) =>
        {
            profile.GiveLeaveBack(leaveRequest.LeaveType, leaveRequest.Days);
            leaveRequest.Status = LeaveRequestStatus.Rejected;
            leaveRequest.RejectionReason = rejectionReason;
            AddActivityLog(
                managerId,
                ActivityAction.LeaveRejected,
                $"Manager rejected leave request from {leaveRequest.StartDate:yyyy-MM-dd} to {leaveRequest.EndDate:yyyy-MM-dd}: {rejectionReason}",
                leaveRequest.Id,
                now);
            return NewNotification(
                leaveRequest,
                NotificationType.RequestRejected,
                $"Your leave request from {leaveRequest.StartDate:yyyy-MM-dd} to {leaveRequest.EndDate:yyyy-MM-dd} was rejected: {rejectionReason}",
                now);
        }, cancellationToken);
    }

    private async Task<LeaveOperationResult> DecideAsync(
        string operation,
        Guid id,
        Guid managerId,
        uint? version,
        string wrongState,
        Func<EmployeeProfile, LeaveRequest, DateTime, Notification> decide,
        CancellationToken cancellationToken)
    {
        if (await repository.FindEmployeeIdAsync(id, cancellationToken) is not { } employeeId)
        {
            return LeaveOperationResult.NotFound();
        }

        if (!await repository.IsManagerOfEmployeeAsync(managerId, employeeId, cancellationToken))
        {
            return LeaveOperationResult.Forbidden();
        }

        var (result, notification) = await transactions.RunAsync<(LeaveOperationResult, Notification?)>(async token =>
        {
            var profile = await repository.LockEmployeeProfileAsync(employeeId, token);
            var leaveRequest = await repository.LockLeaveRequestAsync(id, token);
            if (profile is null || leaveRequest is null)
            {
                return (LeaveOperationResult.NotFound(), null);
            }

            if (leaveRequest.Status != LeaveRequestStatus.Pending)
            {
                return (LeaveOperationResult.Conflict(wrongState), null);
            }

            if (version is not null && version != leaveRequest.Version)
            {
                return (LeaveOperationResult.Conflict(ChangedMeanwhile), null);
            }

            var now = DateTime.UtcNow;
            leaveRequest.UpdatedAt = now;
            var decided = decide(profile, leaveRequest, now);
            repository.AddNotification(decided);
            await repository.SaveChangesAsync(token);
            return (LeaveOperationResult.Success(), decided);
        }, cancellationToken);

        metrics.Operation(operation, result.Status);

        // Only now, so nobody hears about a decision that was rolled back
        if (notification is not null)
        {
            await hubContext.Clients.Group(notification.UserId.ToString()).SendAsync(
                "ReceiveNotification",
                NotificationPayload.FromEntity(notification),
                cancellationToken);
        }

        return result;
    }

    private static LeaveOperationResult<LeaveRequestResponse>? CheckPeriod(
        string leaveType,
        DateOnly startDate,
        DateOnly endDate,
        out LeaveType parsed)
    {
        if (!Enum.TryParse(leaveType, ignoreCase: true, out parsed) || !Enum.IsDefined(parsed))
        {
            return LeaveOperationResult<LeaveRequestResponse>.BadRequest("Invalid leave type");
        }

        return endDate < startDate
            ? LeaveOperationResult<LeaveRequestResponse>.BadRequest("End date must be on or after start date")
            : null;
    }

    private async Task<LeaveOperationResult<LeaveRequestResponse>?> FindConflictAsync(
        Guid employeeId,
        string idempotencyKey,
        DateOnly startDate,
        DateOnly endDate,
        Guid? exceptId,
        CancellationToken cancellationToken)
    {
        if (await repository.ExistsByIdempotencyKeyAsync(idempotencyKey, exceptId, cancellationToken))
        {
            return LeaveOperationResult<LeaveRequestResponse>.Conflict("Duplicate request for same leave period");
        }

        return await repository.HasOverlapAsync(employeeId, startDate, endDate, exceptId, cancellationToken)
            ? LeaveOperationResult<LeaveRequestResponse>.Conflict("Overlapping request exists")
            : null;
    }

    private async Task<bool> CanViewAsync(
        Guid employeeId,
        Guid requesterId,
        UserRole role,
        CancellationToken cancellationToken)
    {
        return role switch
        {
            UserRole.HRAdmin => true,
            UserRole.Employee => employeeId == requesterId,
            UserRole.Manager => await repository.IsManagerOfEmployeeAsync(requesterId, employeeId, cancellationToken),
            _ => false
        };
    }

    private static Notification NewNotification(
        LeaveRequest leaveRequest,
        NotificationType type,
        string message,
        DateTime createdAt)
    {
        return new Notification
        {
            Id = Guid.NewGuid(),
            UserId = leaveRequest.EmployeeId,
            Message = message,
            Type = type,
            IsRead = false,
            CreatedAt = createdAt,
            LeaveRequestId = leaveRequest.Id
        };
    }

    private void AddActivityLog(
        Guid actorUserId,
        ActivityAction action,
        string message,
        Guid leaveRequestId,
        DateTime createdAt)
    {
        repository.AddActivityLog(new ActivityLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = actorUserId,
            Action = action,
            Message = message,
            CreatedAt = createdAt,
            LeaveRequestId = leaveRequestId
        });
    }

    private static string CreateIdempotencyKey(Guid employeeId, LeaveType leaveType, DateOnly startDate, DateOnly endDate)
    {
        var input = $"{employeeId:N}|{leaveType}|{startDate:yyyy-MM-dd}|{endDate:yyyy-MM-dd}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(hash);
    }

    private int GetExpiryDays()
    {
        return int.TryParse(configuration["LEAVE_REQUEST_EXPIRE_DAYS"], out var days) ? days : 30;
    }

    private static LeaveRequestResponse ToResponse(LeaveRequest request)
    {
        return new LeaveRequestResponse(
            request.Id,
            request.EmployeeId,
            request.LeaveType.ToString(),
            request.StartDate,
            request.EndDate,
            request.Reason,
            request.Status.ToString(),
            request.RejectionReason,
            request.CreatedAt,
            request.UpdatedAt,
            request.ExpiresAt,
            request.Version);
    }
}
