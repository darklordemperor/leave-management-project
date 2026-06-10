using System.Security.Cryptography;
using System.Text;
using LeaveManagement.API.Domain.Entities;
using LeaveManagement.API.Domain.Enums;
using LeaveManagement.API.Hubs;
using LeaveManagement.API.LeaveRequests.Contracts;
using LeaveManagement.API.Notifications;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.API.LeaveRequests;

public sealed class LeaveRequestService(
    ILeaveRequestRepository repository,
    IConfiguration configuration,
    IHubContext<NotificationHub> hubContext)
{
    public async Task<LeaveOperationResult<LeaveRequestResponse>> CreateAsync(
        Guid employeeId,
        CreateLeaveRequestRequest request,
        CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<LeaveType>(request.LeaveType, ignoreCase: true, out var leaveType))
        {
            return LeaveOperationResult<LeaveRequestResponse>.BadRequest("Invalid leave type");
        }

        if (request.EndDate < request.StartDate)
        {
            return LeaveOperationResult<LeaveRequestResponse>.BadRequest("End date must be on or after start date");
        }

        var idempotencyKey = CreateIdempotencyKey(employeeId, leaveType, request.StartDate, request.EndDate);
        var exists = await repository.ExistsByIdempotencyKeyAsync(idempotencyKey, cancellationToken);

        if (exists)
        {
            return LeaveOperationResult<LeaveRequestResponse>.Conflict("Duplicate request for same leave period");
        }

        var overlaps = await repository.HasOverlapAsync(employeeId, request.StartDate, request.EndDate, cancellationToken);

        if (overlaps)
        {
            return LeaveOperationResult<LeaveRequestResponse>.Conflict("Overlapping request exists");
        }

        var profile = await repository.FindEmployeeProfileAsync(employeeId, cancellationToken);
        if (profile is null)
        {
            return LeaveOperationResult<LeaveRequestResponse>.Forbidden();
        }

        var days = CountDays(request.StartDate, request.EndDate);
        if (!HasSufficientBalance(profile, leaveType, days))
        {
            return LeaveOperationResult<LeaveRequestResponse>.Unprocessable("Insufficient leave balance");
        }

        var now = DateTime.UtcNow;
        DeductBalance(profile, leaveType, days);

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

        try
        {
            await repository.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return LeaveOperationResult<LeaveRequestResponse>.Conflict("Concurrent modification, please retry");
        }
        catch (DbUpdateException)
        {
            return LeaveOperationResult<LeaveRequestResponse>.Conflict("Duplicate request for same leave period");
        }

        return LeaveOperationResult<LeaveRequestResponse>.Success(ToResponse(leaveRequest));
    }

    public async Task<IReadOnlyList<LeaveRequestResponse>> ListAsync(
        Guid requesterId,
        UserRole role,
        string? status,
        string? leaveType,
        DateOnly? dateFrom,
        DateOnly? dateTo,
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
            cancellationToken);

        return requests.Select(ToResponse).ToList();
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
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var result = await CancelOnceAsync(id, employeeId, cancellationToken);

            if (result.Status != LeaveOperationStatus.Conflict
                || result.Message != "Concurrent modification, please retry"
                || attempt == 1)
            {
                return result;
            }
        }

        return LeaveOperationResult.Conflict("Concurrent modification, please retry");
    }

    public async Task<LeaveOperationResult> ApproveAsync(Guid id, Guid managerId, CancellationToken cancellationToken)
    {
        var leaveRequest = await repository.FindLeaveRequestAsync(id, cancellationToken);
        if (leaveRequest is null)
        {
            return LeaveOperationResult.NotFound();
        }

        if (!await IsManagerOfEmployeeAsync(managerId, leaveRequest.EmployeeId, cancellationToken))
        {
            return LeaveOperationResult.Forbidden();
        }

        if (leaveRequest.Status != LeaveRequestStatus.Pending)
        {
            return LeaveOperationResult.Conflict("Request cannot be approved in current state");
        }

        leaveRequest.Status = LeaveRequestStatus.Approved;
        var now = DateTime.UtcNow;
        leaveRequest.UpdatedAt = now;
        AddActivityLog(
            managerId,
            ActivityAction.LeaveApproved,
            $"Manager approved leave request from {leaveRequest.StartDate:yyyy-MM-dd} to {leaveRequest.EndDate:yyyy-MM-dd}.",
            leaveRequest.Id,
            now);

        await AddAndBroadcastNotificationAsync(
            leaveRequest.EmployeeId,
            leaveRequest.Id,
            NotificationType.RequestApproved,
            $"Your leave request from {leaveRequest.StartDate:yyyy-MM-dd} to {leaveRequest.EndDate:yyyy-MM-dd} has been approved.",
            cancellationToken);

        await repository.SaveChangesAsync(cancellationToken);
        return LeaveOperationResult.Success();
    }

    public async Task<LeaveOperationResult> RejectAsync(
        Guid id,
        Guid managerId,
        string rejectionReason,
        CancellationToken cancellationToken)
    {
        var leaveRequest = await repository.FindLeaveRequestAsync(id, cancellationToken);
        if (leaveRequest is null)
        {
            return LeaveOperationResult.NotFound();
        }

        if (!await IsManagerOfEmployeeAsync(managerId, leaveRequest.EmployeeId, cancellationToken))
        {
            return LeaveOperationResult.Forbidden();
        }

        if (leaveRequest.Status != LeaveRequestStatus.Pending)
        {
            return LeaveOperationResult.Conflict("Request cannot be rejected in current state");
        }

        var profile = await repository.FindEmployeeProfileAsync(leaveRequest.EmployeeId, cancellationToken);
        if (profile is null)
        {
            return LeaveOperationResult.Forbidden();
        }

        RestoreBalance(profile, leaveRequest);
        leaveRequest.Status = LeaveRequestStatus.Rejected;
        leaveRequest.RejectionReason = rejectionReason;
        var now = DateTime.UtcNow;
        leaveRequest.UpdatedAt = now;
        AddActivityLog(
            managerId,
            ActivityAction.LeaveRejected,
            $"Manager rejected leave request from {leaveRequest.StartDate:yyyy-MM-dd} to {leaveRequest.EndDate:yyyy-MM-dd}: {rejectionReason}",
            leaveRequest.Id,
            now);

        await AddAndBroadcastNotificationAsync(
            leaveRequest.EmployeeId,
            leaveRequest.Id,
            NotificationType.RequestRejected,
            $"Your leave request from {leaveRequest.StartDate:yyyy-MM-dd} to {leaveRequest.EndDate:yyyy-MM-dd} was rejected: {rejectionReason}",
            cancellationToken);

        await repository.SaveChangesAsync(cancellationToken);
        return LeaveOperationResult.Success();
    }

    private async Task<LeaveOperationResult> CancelOnceAsync(Guid id, Guid employeeId, CancellationToken cancellationToken)
    {
        var leaveRequest = await repository.FindLeaveRequestAsync(id, cancellationToken);
        if (leaveRequest is null)
        {
            return LeaveOperationResult.NotFound();
        }

        if (leaveRequest.EmployeeId != employeeId)
        {
            return LeaveOperationResult.Forbidden();
        }

        if (leaveRequest.Status != LeaveRequestStatus.Pending)
        {
            return LeaveOperationResult.Conflict("Request cannot be cancelled in current state");
        }

        var profile = await repository.FindEmployeeProfileAsync(employeeId, cancellationToken);
        if (profile is null)
        {
            return LeaveOperationResult.Forbidden();
        }

        RestoreBalance(profile, leaveRequest);
        leaveRequest.Status = LeaveRequestStatus.Cancelled;
        leaveRequest.UpdatedAt = DateTime.UtcNow;

        try
        {
            await repository.SaveChangesAsync(cancellationToken);
            return LeaveOperationResult.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            repository.ClearChanges();
            return LeaveOperationResult.Conflict("Concurrent modification, please retry");
        }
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
            UserRole.Manager => await IsManagerOfEmployeeAsync(requesterId, employeeId, cancellationToken),
            _ => false
        };
    }

    private async Task<bool> IsManagerOfEmployeeAsync(Guid managerId, Guid employeeId, CancellationToken cancellationToken)
    {
        return await repository.IsManagerOfEmployeeAsync(managerId, employeeId, cancellationToken);
    }

    private async Task AddAndBroadcastNotificationAsync(
        Guid employeeId,
        Guid leaveRequestId,
        NotificationType type,
        string message,
        CancellationToken cancellationToken)
    {
        var notification = new Notification
        {
            Id = Guid.NewGuid(),
            UserId = employeeId,
            Message = message,
            Type = type,
            IsRead = false,
            CreatedAt = DateTime.UtcNow,
            LeaveRequestId = leaveRequestId
        };
        repository.AddNotification(notification);

        await hubContext.Clients.Group(employeeId.ToString()).SendAsync(
            "ReceiveNotification",
            NotificationPayload.FromEntity(notification),
            cancellationToken);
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

    private static bool HasSufficientBalance(EmployeeProfile profile, LeaveType leaveType, int days)
    {
        return leaveType switch
        {
            LeaveType.Annual => profile.AnnualLeaveBalance >= days,
            LeaveType.Sick => profile.SickLeaveBalance >= days,
            LeaveType.Personal => true,
            _ => false
        };
    }

    private static void DeductBalance(EmployeeProfile profile, LeaveType leaveType, int days)
    {
        switch (leaveType)
        {
            case LeaveType.Annual:
                profile.AnnualLeaveBalance -= days;
                break;
            case LeaveType.Sick:
                profile.SickLeaveBalance -= days;
                break;
        }
    }

    private static void RestoreBalance(EmployeeProfile profile, LeaveRequest request)
    {
        var days = CountDays(request.StartDate, request.EndDate);

        switch (request.LeaveType)
        {
            case LeaveType.Annual:
                profile.AnnualLeaveBalance += days;
                break;
            case LeaveType.Sick:
                profile.SickLeaveBalance += days;
                break;
        }
    }

    private static int CountDays(DateOnly startDate, DateOnly endDate)
    {
        return endDate.DayNumber - startDate.DayNumber + 1;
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
            request.ExpiresAt);
    }
}
