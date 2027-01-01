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
    ILeaveTypeRepository types,
    ILeaveAttachmentRepository attachments,
    IOutbox outbox,
    ITransactionRunner transactions,
    IConfiguration configuration,
    LeaveMetrics metrics)
{
    private const string ChangedMeanwhile = "Concurrent modification, please retry";
    public const string TeamDayFull = "Too many people of your team are away on ";
    public const string AttachmentRequired = "This leave needs an attachment before it can be approved";
    public const string NoticeTooShort = " days advance notice";
    public const string InvalidLeaveType = "Invalid leave type";
    public const string NotApproved = "Only approved leave can be cancelled this way";
    public const string CancellationPending = "Your manager was already asked to cancel this leave";
    public const string NoCancellation = "Nobody asked to cancel this leave";
    public const string LeaveStarted = "Leave that has started cannot be cancelled";
    public const string NoManager = "You have no manager who could cancel this leave. Please ask HR.";
    public static readonly string InvalidReason = $"Reason is missing or longer than {LeaveRequest.MaxReasonLength} characters";

    public async Task<LeaveOperationResult<LeaveRequestResponse>> CreateAsync(
        Guid employeeId,
        CreateLeaveRequestRequest request,
        CancellationToken cancellationToken)
    {
        if (await types.FindAsync(request.LeaveType, cancellationToken) is not { IsActive: true } type)
        {
            return LeaveOperationResult<LeaveRequestResponse>.BadRequest(InvalidLeaveType);
        }

        if (Check(request.StartDate, request.EndDate, request.Reason, request.HalfDay, out var halfDay) is { } invalid)
        {
            return invalid;
        }

        if (CheckNotice(type, request.StartDate) is { } tooLate)
        {
            return tooLate;
        }

        var result = await transactions.RunAsync(async token =>
        {
            // The lock makes simultaneous requests of one employee wait here, so the checks below stay true
            var profile = await repository.LockEmployeeProfileAsync(employeeId, token);
            if (profile is null)
            {
                return LeaveOperationResult<LeaveRequestResponse>.Forbidden();
            }

            var team = await LockTeamAsync(profile, type, token);
            var idempotencyKey = CreateIdempotencyKey(employeeId, type.Name, request.StartDate, request.EndDate, halfDay);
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
            if (!profile.TryTakeLeave(type, days))
            {
                return LeaveOperationResult<LeaveRequestResponse>.Unprocessable("Insufficient leave balance");
            }

            var now = DateTime.UtcNow;
            var leaveRequest = new LeaveRequest
            {
                Id = Guid.NewGuid(),
                EmployeeId = employeeId,
                LeaveType = type.Name,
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
                $"Employee submitted {type.Name} leave from {request.StartDate:yyyy-MM-dd} to {request.EndDate:yyyy-MM-dd}.",
                leaveRequest.Id,
                now);

            outbox.Add(LeaveEvent.From(leaveRequest, LeaveEventType.Requested, now));
            await repository.SaveChangesAsync(token);
            return LeaveOperationResult<LeaveRequestResponse>.Success(ToResponse(leaveRequest, profile.FullName, type, 0));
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
        if (await types.FindAsync(request.LeaveType, cancellationToken) is not { } type)
        {
            return LeaveOperationResult<LeaveRequestResponse>.BadRequest(InvalidLeaveType);
        }

        if (Check(request.StartDate, request.EndDate, request.Reason, request.HalfDay, out var halfDay) is { } invalid)
        {
            return invalid;
        }

        if (CheckNotice(type, request.StartDate) is { } tooLate)
        {
            return tooLate;
        }

        var result = await transactions.RunAsync(async token =>
        {
            var profile = await repository.LockEmployeeProfileAsync(employeeId, token);
            var team = await LockTeamAsync(profile, type, token);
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

            // A waiting request may keep a type that HR has hidden since
            if (!type.IsActive && leaveRequest.LeaveType != type.Name)
            {
                return LeaveOperationResult<LeaveRequestResponse>.BadRequest(InvalidLeaveType);
            }

            var idempotencyKey = CreateIdempotencyKey(employeeId, type.Name, request.StartDate, request.EndDate, halfDay);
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
            if (!profile.TryTakeLeave(type, days))
            {
                return LeaveOperationResult<LeaveRequestResponse>.Unprocessable("Insufficient leave balance");
            }

            var now = DateTime.UtcNow;
            leaveRequest.LeaveType = type.Name;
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
                $"Employee changed the request to {type.Name} leave from {request.StartDate:yyyy-MM-dd} to {request.EndDate:yyyy-MM-dd}.",
                leaveRequest.Id,
                now);

            outbox.Add(LeaveEvent.From(leaveRequest, LeaveEventType.Updated, now));
            await repository.SaveChangesAsync(token);
            return LeaveOperationResult<LeaveRequestResponse>.Success(ToResponse(
                leaveRequest, profile.FullName, type, await CountAttachmentsAsync(id, token)));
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
        bool cancellationRequested,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var parsedStatus = Enum.TryParse<LeaveRequestStatus>(status, ignoreCase: true, out var leaveStatus)
            ? leaveStatus
            : (LeaveRequestStatus?)null;
        var leaveTypes = (await types.ListAsync(cancellationToken))
            .ToDictionary(type => type.Name, StringComparer.OrdinalIgnoreCase);

        var requests = await repository.ListScopedAsync(
            requesterId,
            role,
            parsedStatus,
            leaveTypes.GetValueOrDefault(leaveType ?? "")?.Name,
            dateFrom,
            dateTo,
            cancellationRequested,
            page,
            cancellationToken);

        var names = await repository.ListEmployeeNamesAsync(
            [.. requests.Select(request => request.EmployeeId).Distinct()], cancellationToken);
        var files = await attachments.CountAsync([.. requests.Select(request => request.Id)], cancellationToken);
        return Page<LeaveRequestResponse>.From(
            [.. requests.Select(request => ToResponse(
                request,
                names.GetValueOrDefault(request.EmployeeId, ""),
                leaveTypes.GetValueOrDefault(request.LeaveType),
                files.GetValueOrDefault(request.Id)))],
            page.Limit,
            request => new PageCursor(request.CreatedAt, request.Id));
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
        return ToResponse(
            leaveRequest,
            names.GetValueOrDefault(leaveRequest.EmployeeId, ""),
            await types.FindAsync(leaveRequest.LeaveType, cancellationToken),
            await CountAttachmentsAsync(id, cancellationToken));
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

    /// <summary>Asks the manager to cancel approved leave. It stays approved until the manager agrees.</summary>
    public async Task<LeaveOperationResult> RequestCancellationAsync(
        Guid id,
        Guid employeeId,
        string reason,
        CancellationToken cancellationToken)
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

            if (leaveRequest.Status != LeaveRequestStatus.Approved)
            {
                return LeaveOperationResult.Conflict(NotApproved);
            }

            if (leaveRequest.CancellationRequestedAt is not null)
            {
                return LeaveOperationResult.Conflict(CancellationPending);
            }

            if (HasStarted(leaveRequest))
            {
                return LeaveOperationResult.Conflict(LeaveStarted);
            }

            if (profile.ManagerId is not { } managerId)
            {
                return LeaveOperationResult.Conflict(NoManager);
            }

            var type = await types.FindAsync(leaveRequest.LeaveType, token);
            var now = DateTime.UtcNow;
            leaveRequest.CancellationRequestedAt = now;
            leaveRequest.CancellationReason = reason;
            leaveRequest.UpdatedAt = now;
            AddActivityLog(
                employeeId,
                ActivityAction.CancellationRequested,
                $"Employee asked to cancel approved {leaveRequest.LeaveType} leave from {leaveRequest.StartDate:yyyy-MM-dd} to {leaveRequest.EndDate:yyyy-MM-dd}.",
                leaveRequest.Id,
                now);
            outbox.Add(LeaveEvent.From(leaveRequest, LeaveEventType.CancellationRequested, now, managerId, type?.ThaiName));

            await repository.SaveChangesAsync(token);
            return LeaveOperationResult.Success();
        }, cancellationToken);

        metrics.Operation("request_cancellation", result.Status);
        return result;
    }

    /// <summary>Cancels approved leave for the employee who asked for it, and returns the days.</summary>
    public Task<LeaveOperationResult> ApproveCancellationAsync(
        Guid id,
        Guid managerId,
        uint? version,
        CancellationToken cancellationToken)
    {
        return DecideAsync("approve_cancellation", id, managerId, version, CheckCancellation, (profile, leaveRequest, now) =>
        {
            profile.GiveLeaveBack(leaveRequest.LeaveType, leaveRequest.Days);
            leaveRequest.Status = LeaveRequestStatus.Cancelled;
            AddActivityLog(
                managerId,
                ActivityAction.LeaveCancelled,
                $"Manager cancelled approved {leaveRequest.LeaveType} leave from {leaveRequest.StartDate:yyyy-MM-dd} to {leaveRequest.EndDate:yyyy-MM-dd} for the employee.",
                leaveRequest.Id,
                now);
            return LeaveEventType.CancellationApproved;
        }, cancellationToken, (leaveRequest, _) => Task.FromResult(
            HasStarted(leaveRequest) ? LeaveOperationResult.Conflict(LeaveStarted) : null));
    }

    /// <summary>The leave stays approved, and the employee may ask again.</summary>
    public Task<LeaveOperationResult> DeclineCancellationAsync(
        Guid id,
        Guid managerId,
        uint? version,
        CancellationToken cancellationToken)
    {
        return DecideAsync("decline_cancellation", id, managerId, version, CheckCancellation, (_, leaveRequest, now) =>
        {
            leaveRequest.CancellationRequestedAt = null;
            leaveRequest.CancellationReason = null;
            AddActivityLog(
                managerId,
                ActivityAction.CancellationDeclined,
                $"Manager declined to cancel approved {leaveRequest.LeaveType} leave from {leaveRequest.StartDate:yyyy-MM-dd} to {leaveRequest.EndDate:yyyy-MM-dd}.",
                leaveRequest.Id,
                now);
            return LeaveEventType.CancellationDeclined;
        }, cancellationToken);
    }

    /// <summary>Approves the version the manager looked at, or without one whatever the request says now.</summary>
    public Task<LeaveOperationResult> ApproveAsync(Guid id, Guid managerId, uint? version, CancellationToken cancellationToken)
    {
        return DecideAsync("approve", id, managerId, version, CheckPending("Request cannot be approved in current state"), (_, leaveRequest, now) =>
        {
            leaveRequest.Status = LeaveRequestStatus.Approved;
            AddActivityLog(
                managerId,
                ActivityAction.LeaveApproved,
                $"Manager approved leave request from {leaveRequest.StartDate:yyyy-MM-dd} to {leaveRequest.EndDate:yyyy-MM-dd}.",
                leaveRequest.Id,
                now);
            return LeaveEventType.Approved;
        }, cancellationToken, CheckAttachmentAsync);
    }

    /// <summary>Rejects the version the manager looked at, or without one whatever the request says now.</summary>
    public Task<LeaveOperationResult> RejectAsync(
        Guid id,
        Guid managerId,
        string rejectionReason,
        uint? version,
        CancellationToken cancellationToken)
    {
        return DecideAsync("reject", id, managerId, version, CheckPending("Request cannot be rejected in current state"), (profile, leaveRequest, now) =>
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
        Func<LeaveRequest, string?> wrongState,
        Func<EmployeeProfile, LeaveRequest, DateTime, LeaveEventType> decide,
        CancellationToken cancellationToken,
        Func<LeaveRequest, CancellationToken, Task<LeaveOperationResult?>>? check = null)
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

            if (wrongState(leaveRequest) is { } wrong)
            {
                return LeaveOperationResult.Conflict(wrong);
            }

            if (version is not null && version != leaveRequest.Version)
            {
                return LeaveOperationResult.Conflict(ChangedMeanwhile);
            }

            if (check is not null && await check(leaveRequest, token) is { } refused)
            {
                return refused;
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

    private static Func<LeaveRequest, string?> CheckPending(string wrongState)
    {
        return leaveRequest => leaveRequest.Status == LeaveRequestStatus.Pending ? null : wrongState;
    }

    private static string? CheckCancellation(LeaveRequest leaveRequest)
    {
        return leaveRequest is { Status: LeaveRequestStatus.Approved, CancellationRequestedAt: not null }
            ? null
            : NoCancellation;
    }

    private static bool HasStarted(LeaveRequest leaveRequest)
    {
        return leaveRequest.StartDate <= DateOnly.FromDateTime(DateTime.UtcNow);
    }

    /// <summary>Employees can only add a file to a request that exists, so what is missing stops the approval.</summary>
    private async Task<LeaveOperationResult?> CheckAttachmentAsync(LeaveRequest leaveRequest, CancellationToken cancellationToken)
    {
        var type = await types.FindAsync(leaveRequest.LeaveType, cancellationToken);
        return type?.NeedsAttachment(leaveRequest.Days) == true
               && await CountAttachmentsAsync(leaveRequest.Id, cancellationToken) == 0
            ? LeaveOperationResult.Conflict(AttachmentRequired)
            : null;
    }

    private async Task<int> CountAttachmentsAsync(Guid leaveRequestId, CancellationToken cancellationToken)
    {
        return (await attachments.CountAsync([leaveRequestId], cancellationToken)).GetValueOrDefault(leaveRequestId);
    }

    private static LeaveOperationResult<LeaveRequestResponse>? CheckNotice(
        LeaveTypeDefinition type,
        DateOnly startDate)
    {
        return type.MinNoticeDays > 0
               && startDate < DateOnly.FromDateTime(DateTime.UtcNow).AddDays(type.MinNoticeDays)
            ? LeaveOperationResult<LeaveRequestResponse>.BadRequest(
                $"{type.Name} leave requires at least {type.MinNoticeDays}{NoticeTooShort}")
            : null;
    }

    private static LeaveOperationResult<LeaveRequestResponse>? Check(
        DateOnly startDate,
        DateOnly endDate,
        string? reason,
        string? halfDayInput,
        out HalfDayPart halfDay)
    {
        halfDay = HalfDayPart.Full;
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
    /// has no manager, or the type of leave takes no place, such as sick leave, which nobody plans.
    /// </summary>
    private async Task<ManagerProfile?> LockTeamAsync(
        EmployeeProfile? employee,
        LeaveTypeDefinition type,
        CancellationToken cancellationToken)
    {
        if (employee?.ManagerId is not { } managerId || !type.CountsForTeamLimit)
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
        string leaveType,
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

    private static LeaveRequestResponse ToResponse(
        LeaveRequest request,
        string employeeName,
        LeaveTypeDefinition? type,
        int attachmentCount)
    {
        return new LeaveRequestResponse(
            request.Id,
            request.EmployeeId,
            employeeName,
            request.LeaveType,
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
            request.HalfDay.ToString(),
            attachmentCount,
            type?.NeedsAttachment(request.Days) == true,
            request.CancellationRequestedAt,
            request.CancellationReason);
    }
}
