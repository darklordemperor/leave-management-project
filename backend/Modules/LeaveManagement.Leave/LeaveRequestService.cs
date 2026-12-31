using System.Security.Cryptography;
using System.Text;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Api;
using LeaveManagement.Shared.Data;
using LeaveManagement.Shared.Messaging;

namespace LeaveManagement.Leave;

internal sealed class LeaveRequestService(
    ILeaveRequestRepository repository,
    ITeamRepository teams,
    IOutbox outbox,
    ITransactionRunner transactions,
    IConfiguration configuration,
    LeaveMetrics metrics)
{
    private const string ChangedMeanwhile = "Concurrent modification, please retry";
    public const string TeamDayFull = "Too many people of your team are away on ";
    public static readonly string InvalidReason = $"Reason is missing or longer than {LeaveRequest.MaxReasonLength} characters";

    public async Task<LeaveOperationResult<LeaveRequestResponse>> CreateAsync(
        Guid employeeId,
        CreateLeaveRequestRequest request,
        CancellationToken cancellationToken)
    {
        if (Check(request.LeaveType, request.StartDate, request.EndDate, request.Reason, request.HalfDay, out var leaveType, out var halfDay) is { } invalid)
        {
            return invalid;
        }

        if (leaveType == LeaveType.Annual
            && await teams.GetPolicyAsync(cancellationToken) is { AnnualMinNoticeDays: > 0 } policy)
        {
            var earliest = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(policy.AnnualMinNoticeDays);
            if (request.StartDate < earliest)
            {
                return LeaveOperationResult<LeaveRequestResponse>.BadRequest(
                    $"Annual leave requires at least {policy.AnnualMinNoticeDays} days advance notice");
            }
        }

        var result = await transactions.RunAsync(async token =>
        {
            // The lock makes simultaneous requests of one employee wait here, so the checks below stay true
            var profile = await repository.LockEmployeeProfileAsync(employeeId, token);
            if (profile is null)
            {
                return LeaveOperationResult<LeaveRequestResponse>.Forbidden();
            }

            var team = await LockTeamAsync(profile, leaveType, token);
            var idempotencyKey = CreateIdempotencyKey(employeeId, leaveType, request.StartDate, request.EndDate, halfDay);
            if (await FindConflictAsync(employeeId, idempotencyKey, request.StartDate, request.EndDate, null, token) is { } conflict)
            {
                return conflict;
            }

            var holidays = await teams.ListHolidayDatesAsync(request.StartDate, request.EndDate, token);
            if (await FindFullDayAsync(team, employeeId, request.StartDate, request.EndDate, holidays, token) is { } fullDay)
            {
                return fullDay;
            }

            var days = LeaveRequest.CountWorkingDays(request.StartDate, request.EndDate, holidays, halfDay);
            if (!profile.TryTakeLeave(leaveType, days))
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
                Days = days,
                HalfDay = halfDay,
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

            outbox.Add(LeaveEvent.From(leaveRequest, LeaveEventType.Requested, now));
            await repository.SaveChangesAsync(token);
            return LeaveOperationResult<LeaveRequestResponse>.Success(ToResponse(leaveRequest, profile.FullName));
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
        if (Check(request.LeaveType, request.StartDate, request.EndDate, request.Reason, request.HalfDay, out var leaveType, out var halfDay) is { } invalid)
        {
            return invalid;
        }

        if (leaveType == LeaveType.Annual
            && await teams.GetPolicyAsync(cancellationToken) is { AnnualMinNoticeDays: > 0 } policy)
        {
            var earliest = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(policy.AnnualMinNoticeDays);
            if (request.StartDate < earliest)
            {
                return LeaveOperationResult<LeaveRequestResponse>.BadRequest(
                    $"Annual leave requires at least {policy.AnnualMinNoticeDays} days advance notice");
            }
        }

        var result = await transactions.RunAsync(async token =>
        {
            var profile = await repository.LockEmployeeProfileAsync(employeeId, token);
            var team = await LockTeamAsync(profile, leaveType, token);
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

            var idempotencyKey = CreateIdempotencyKey(employeeId, leaveType, request.StartDate, request.EndDate, halfDay);
            if (await FindConflictAsync(employeeId, idempotencyKey, request.StartDate, request.EndDate, id, token) is { } conflict)
            {
                return conflict;
            }

            var holidays = await teams.ListHolidayDatesAsync(request.StartDate, request.EndDate, token);
            if (await FindFullDayAsync(team, employeeId, request.StartDate, request.EndDate, holidays, token) is { } fullDay)
            {
                return fullDay;
            }

            profile.GiveLeaveBack(leaveRequest.LeaveType, leaveRequest.Days);
            var days = LeaveRequest.CountWorkingDays(request.StartDate, request.EndDate, holidays, halfDay);
            if (!profile.TryTakeLeave(leaveType, days))
            {
                return LeaveOperationResult<LeaveRequestResponse>.Unprocessable("Insufficient leave balance");
            }

            var now = DateTime.UtcNow;
            leaveRequest.LeaveType = leaveType;
            leaveRequest.StartDate = request.StartDate;
            leaveRequest.EndDate = request.EndDate;
            leaveRequest.Days = days;
            leaveRequest.HalfDay = halfDay;
            leaveRequest.Reason = request.Reason;
            leaveRequest.IdempotencyKey = idempotencyKey;
            leaveRequest.UpdatedAt = now;
            AddActivityLog(
                employeeId,
                ActivityAction.LeaveUpdated,
                $"Employee changed the request to {leaveType} leave from {request.StartDate:yyyy-MM-dd} to {request.EndDate:yyyy-MM-dd}.",
                leaveRequest.Id,
                now);

            outbox.Add(LeaveEvent.From(leaveRequest, LeaveEventType.Updated, now));
            await repository.SaveChangesAsync(token);
            return LeaveOperationResult<LeaveRequestResponse>.Success(ToResponse(leaveRequest, profile.FullName));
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

        var names = await repository.ListEmployeeNamesAsync(
            [.. requests.Select(request => request.EmployeeId).Distinct()], cancellationToken);
        return Page<LeaveRequestResponse>.From(
            [.. requests.Select(request => ToResponse(request, names.GetValueOrDefault(request.EmployeeId, "")))], page.Limit, request => new PageCursor(request.CreatedAt, request.Id));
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

        var names = await repository.ListEmployeeNamesAsync([leaveRequest.EmployeeId], cancellationToken);
        return ToResponse(leaveRequest, names.GetValueOrDefault(leaveRequest.EmployeeId, ""));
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
            var now = DateTime.UtcNow;
            leaveRequest.Status = LeaveRequestStatus.Cancelled;
            leaveRequest.UpdatedAt = now;
            AddActivityLog(
                employeeId,
                ActivityAction.LeaveCancelled,
                $"Employee cancelled {leaveRequest.LeaveType} leave from {leaveRequest.StartDate:yyyy-MM-dd} to {leaveRequest.EndDate:yyyy-MM-dd}.",
                leaveRequest.Id,
                now);
            outbox.Add(LeaveEvent.From(leaveRequest, LeaveEventType.Cancelled, now));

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
            return LeaveEventType.Approved;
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
            return LeaveEventType.Rejected;
        }, cancellationToken);
    }

    private async Task<LeaveOperationResult> DecideAsync(
        string operation,
        Guid id,
        Guid managerId,
        uint? version,
        string wrongState,
        Func<EmployeeProfile, LeaveRequest, DateTime, LeaveEventType> decide,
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

        var result = await transactions.RunAsync(async token =>
        {
            var profile = await repository.LockEmployeeProfileAsync(employeeId, token);
            var leaveRequest = await repository.LockLeaveRequestAsync(id, token);
            if (profile is null || leaveRequest is null)
            {
                return LeaveOperationResult.NotFound();
            }

            if (leaveRequest.Status != LeaveRequestStatus.Pending)
            {
                return LeaveOperationResult.Conflict(wrongState);
            }

            if (version is not null && version != leaveRequest.Version)
            {
                return LeaveOperationResult.Conflict(ChangedMeanwhile);
            }

            var now = DateTime.UtcNow;
            leaveRequest.UpdatedAt = now;
            var decision = decide(profile, leaveRequest, now);
            // The employee gets a notification when this event comes back from Kafka
            outbox.Add(LeaveEvent.From(leaveRequest, decision, now));
            await repository.SaveChangesAsync(token);
            return LeaveOperationResult.Success();
        }, cancellationToken);

        metrics.Operation(operation, result.Status);
        return result;
    }

    private static LeaveOperationResult<LeaveRequestResponse>? Check(
        string leaveType,
        DateOnly startDate,
        DateOnly endDate,
        string? reason,
        string? halfDayInput,
        out LeaveType parsed,
        out HalfDayPart halfDay)
    {
        halfDay = HalfDayPart.Full;
        if (!Enum.TryParse(leaveType, ignoreCase: true, out parsed) || !Enum.IsDefined(parsed))
        {
            return LeaveOperationResult<LeaveRequestResponse>.BadRequest("Invalid leave type");
        }

        if (!string.IsNullOrWhiteSpace(halfDayInput))
        {
            if (!Enum.TryParse(halfDayInput, ignoreCase: true, out halfDay) || !Enum.IsDefined(halfDay))
            {
                return LeaveOperationResult<LeaveRequestResponse>.BadRequest("Invalid half-day option");
            }
        }

        if (endDate < startDate)
        {
            return LeaveOperationResult<LeaveRequestResponse>.BadRequest("End date must be on or after start date");
        }

        if (halfDay != HalfDayPart.Full && startDate != endDate)
        {
            return LeaveOperationResult<LeaveRequestResponse>.BadRequest("Half-day leave must be on a single date");
        }

        return reason is not { Length: <= LeaveRequest.MaxReasonLength }
            ? LeaveOperationResult<LeaveRequestResponse>.BadRequest(InvalidReason)
            : null;
    }

    /// <summary>
    /// Makes everybody who wants a place in the same team wait. Null when no limit applies: there is none, the employee
    /// has no manager, or is sick, which nobody plans.
    /// </summary>
    private async Task<ManagerProfile?> LockTeamAsync(
        EmployeeProfile? employee,
        LeaveType leaveType,
        CancellationToken cancellationToken)
    {
        if (employee?.ManagerId is not { } managerId || leaveType == LeaveType.Sick)
        {
            return null;
        }

        var manager = await teams.LockManagerProfileAsync(managerId, cancellationToken);
        return manager?.MaxAwayPerDay is null ? null : manager;
    }

    /// <summary>A place is taken with the request, not with its approval, so nobody waits for a place that is gone.</summary>
    private async Task<LeaveOperationResult<LeaveRequestResponse>?> FindFullDayAsync(
        ManagerProfile? team,
        Guid employeeId,
        DateOnly startDate,
        DateOnly endDate,
        IReadOnlySet<DateOnly> holidays,
        CancellationToken cancellationToken)
    {
        if (team?.MaxAwayPerDay is not { } maxAwayPerDay)
        {
            return null;
        }

        var away = await teams.ListAwayAsync(team.UserId, startDate, endDate, employeeId, cancellationToken);
        return TeamCalendar.FirstFullDay(away, startDate, endDate, maxAwayPerDay, holidays) is { } day
            ? LeaveOperationResult<LeaveRequestResponse>.Conflict($"{TeamDayFull}{day:yyyy-MM-dd}")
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

    private static string CreateIdempotencyKey(
        Guid employeeId,
        LeaveType leaveType,
        DateOnly startDate,
        DateOnly endDate,
        HalfDayPart halfDay)
    {
        var input = halfDay == HalfDayPart.Full
            ? $"{employeeId:N}|{leaveType}|{startDate:yyyy-MM-dd}|{endDate:yyyy-MM-dd}"
            : $"{employeeId:N}|{leaveType}|{startDate:yyyy-MM-dd}|{endDate:yyyy-MM-dd}|{halfDay}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(hash);
    }

    private int GetExpiryDays()
    {
        return int.TryParse(configuration["LEAVE_REQUEST_EXPIRE_DAYS"], out var days) ? days : 30;
    }

    private static LeaveRequestResponse ToResponse(LeaveRequest request, string employeeName)
    {
        return new LeaveRequestResponse(
            request.Id,
            request.EmployeeId,
            employeeName,
            request.LeaveType.ToString(),
            request.StartDate,
            request.EndDate,
            request.Days,
            request.Reason,
            request.Status.ToString(),
            request.RejectionReason,
            request.CreatedAt,
            request.UpdatedAt,
            request.ExpiresAt,
            request.Version,
            request.HalfDay.ToString());
    }
}
