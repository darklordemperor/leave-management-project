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
    ILeaveCommentRepository comments,
    IBlockedPeriodRepository blockedPeriods,
    ILeavePolicyRepository policies,
    ILeaveDraftRepository drafts,
    IUserDirectory users,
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
    public const string CancellationPending = "You already asked to cancel this leave";
    public const string NoCancellation = "Nobody asked to cancel this leave";
    public const string LeaveStarted = "Leave that has started cannot be cancelled";
    public const string AfterLastDay = "There is no leave after the last working day";
    public const string LeaveBlocked = "Leave is not possible on ";
    public const string WaitsForHr = "You approved this leave already, and HR has to approve it too";
    public const string NotRecorded = "HR can only cancel leave that HR entered";
    public static readonly string InvalidReason = $"Reason is missing or longer than {LeaveRequest.MaxReasonLength} characters";

    /// <param name="employeeId">Who is away.</param>
    /// <param name="request">The leave.</param>
    /// <param name="recordedBy">
    /// The HR admin who enters it for the employee. It is approved at once then, and the notice and the limit of the team do
    /// not matter: usually the employee is away already.
    /// </param>
    /// <param name="cancellationToken">Ends the work.</param>
    public async Task<LeaveOperationResult<LeaveRequestResponse>> CreateAsync(
        Guid employeeId,
        CreateLeaveRequestRequest request,
        Guid? recordedBy,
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

        if (recordedBy is null && CheckNotice(type, request.StartDate) is { } tooLate)
        {
            return tooLate;
        }

        var result = await transactions.RunAsync(async token =>
        {
            // The lock makes simultaneous requests of one employee wait here, so the checks below stay true
            var profile = await repository.LockEmployeeProfileAsync(employeeId, token);
            if (profile is null)
            {
                return recordedBy is null
                    ? LeaveOperationResult<LeaveRequestResponse>.Forbidden()
                    : LeaveOperationResult<LeaveRequestResponse>.NotFound();
            }

            if (request.EndDate > profile.LastWorkingDay)
            {
                return LeaveOperationResult<LeaveRequestResponse>.Unprocessable(AfterLastDay);
            }

            var team = recordedBy is null ? await LockTeamAsync(profile, type, token) : null;
            var idempotencyKey = CreateIdempotencyKey(employeeId, type.Name, request.StartDate, request.EndDate, halfDay);
            if (await FindConflictAsync(employeeId, idempotencyKey, request.StartDate, request.EndDate, null, token) is { } conflict)
            {
                return conflict;
            }

            var holidays = await teams.ListHolidayDatesAsync(request.StartDate, request.EndDate, token);
            if (await FindFullDayAsync(team, profile, request.StartDate, request.EndDate, holidays, token) is { } fullDay)
            {
                return fullDay;
            }

            if (recordedBy is null
                && await FindBlockedDayAsync(type, profile, request.StartDate, request.EndDate, holidays, token) is { } blocked)
            {
                return blocked;
            }

            var now = DateTime.UtcNow;
            var id = Guid.NewGuid();
            var charged = profile.ChargeTo(
                type, LeaveRequest.CountWorkingDaysByYear(
                    request.StartDate, request.EndDate, holidays, halfDay, profile.WorkingDays));
            if (!TryCharge(
                    profile, type, charged, request.EndDate, new BalanceChangeSource(recordedBy ?? employeeId, now, id),
                    out var carriedOver, out var compensatoryDays))
            {
                return LeaveOperationResult<LeaveRequestResponse>.Unprocessable("Insufficient leave balance");
            }

            var leaveRequest = new LeaveRequest
            {
                Id = id,
                EmployeeId = employeeId,
                LeaveType = type.Name,
                StartDate = request.StartDate,
                EndDate = request.EndDate,
                Days = charged.Values.Sum(),
                DaysByYear = charged,
                CarriedOver = carriedOver,
                CompensatoryDays = compensatoryDays,
                WorkingDays = profile.WorkingDays,
                HalfDay = halfDay,
                Reason = request.Reason,
                Status = recordedBy is null ? LeaveRequestStatus.Pending : LeaveRequestStatus.Approved,
                RecordedByUserId = recordedBy,
                IdempotencyKey = idempotencyKey,
                CreatedAt = now,
                UpdatedAt = now,
                ExpiresAt = now.AddDays(GetExpiryDays())
            };

            repository.AddLeaveRequest(leaveRequest);
            AddActivityLog(
                recordedBy ?? employeeId,
                recordedBy is null ? ActivityAction.LeaveRequested : ActivityAction.LeaveRecorded,
                recordedBy is null
                    ? $"Employee submitted {type.Name} leave from {request.StartDate:yyyy-MM-dd} to {request.EndDate:yyyy-MM-dd}."
                    : $"HR admin recorded {type.Name} leave from {request.StartDate:yyyy-MM-dd} to {request.EndDate:yyyy-MM-dd} for {profile.FullName}.",
                leaveRequest.Id,
                now);

            outbox.Add(LeaveEvent.From(
                leaveRequest, recordedBy is null ? LeaveEventType.Requested : LeaveEventType.Recorded, now));
            await repository.SaveChangesAsync(token);
            if (recordedBy is null && request.DraftId is { } draftId)
            {
                await drafts.DeleteAsync(employeeId, draftId, token);
            }

            return LeaveOperationResult<LeaveRequestResponse>.Success(ToResponse(leaveRequest, profile.FullName, type, 0, 0));
        }, cancellationToken);

        metrics.Operation(recordedBy is null ? "create" : "record", result.Status);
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

            if (request.EndDate > profile.LastWorkingDay)
            {
                return LeaveOperationResult<LeaveRequestResponse>.Unprocessable(AfterLastDay);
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
            if (await FindFullDayAsync(team, profile, request.StartDate, request.EndDate, holidays, token) is { } fullDay)
            {
                return fullDay;
            }

            // HR may have blocked these days after the request. Then it stays as it is, and may get shorter
            var isNotLonger = request.StartDate >= leaveRequest.StartDate && request.EndDate <= leaveRequest.EndDate;
            if (!(isNotLonger && leaveRequest.LeaveType == type.Name)
                && await FindBlockedDayAsync(type, profile, request.StartDate, request.EndDate, holidays, token) is { } blocked)
            {
                return blocked;
            }

            var now = DateTime.UtcNow;
            var charged = profile.ChargeTo(
                type, LeaveRequest.CountWorkingDaysByYear(
                    request.StartDate, request.EndDate, holidays, halfDay, profile.WorkingDays));
            // A new reason or date for the same price is nothing for the history of the balance
            if (leaveRequest.LeaveType != type.Name
                || !IsSame(charged, leaveRequest.ChargedDays(profile.BalanceYear))
                // Later leave may need overtime that expires later
                || (type.Name == LeaveType.Compensatory && leaveRequest.EndDate != request.EndDate))
            {
                var source = new BalanceChangeSource(employeeId, now, id);
                profile.GiveLeaveBack(leaveRequest, source);
                if (!TryCharge(
                        profile, type, charged, request.EndDate, source, out var carriedOver, out var compensatoryDays))
                {
                    return LeaveOperationResult<LeaveRequestResponse>.Unprocessable("Insufficient leave balance");
                }

                leaveRequest.CarriedOver = carriedOver;
                leaveRequest.CompensatoryDays = compensatoryDays;
            }

            leaveRequest.LeaveType = type.Name;
            leaveRequest.StartDate = request.StartDate;
            leaveRequest.EndDate = request.EndDate;
            leaveRequest.Charge(charged);
            leaveRequest.WorkingDays = profile.WorkingDays;
            leaveRequest.HalfDay = halfDay;
            leaveRequest.Reason = request.Reason;
            leaveRequest.IdempotencyKey = idempotencyKey;
            // The manager approved something else
            leaveRequest.ManagerApprovedAt = null;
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
                leaveRequest, profile.FullName, type, await CountAttachmentsAsync(id, token), await CountCommentsAsync(id, token)));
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
        LeaveRequestScope scope,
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
            scope,
            page,
            cancellationToken);

        var names = await repository.ListEmployeeNamesAsync(
            [.. requests.Select(request => request.EmployeeId).Distinct()], cancellationToken);
        Guid[] ids = [.. requests.Select(request => request.Id)];
        var files = await attachments.CountAsync(ids, cancellationToken);
        var written = await comments.CountAsync(ids, cancellationToken);
        return Page<LeaveRequestResponse>.From(
            [.. requests.Select(request => ToResponse(
                request,
                names.GetValueOrDefault(request.EmployeeId, ""),
                leaveTypes.GetValueOrDefault(request.LeaveType),
                files.GetValueOrDefault(request.Id),
                written.GetValueOrDefault(request.Id)))],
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

        if (!await repository.CanViewAsync(leaveRequest.EmployeeId, requesterId, role, cancellationToken))
        {
            return null;
        }

        var names = await repository.ListEmployeeNamesAsync([leaveRequest.EmployeeId], cancellationToken);
        return ToResponse(
            leaveRequest,
            names.GetValueOrDefault(leaveRequest.EmployeeId, ""),
            await types.FindAsync(leaveRequest.LeaveType, cancellationToken),
            await CountAttachmentsAsync(id, cancellationToken),
            await CountCommentsAsync(id, cancellationToken));
    }

    /// <summary>
    /// Takes back leave that HR entered, for example for the wrong person. Also when it has started, because HR usually
    /// enters it afterwards.
    /// </summary>
    public async Task<LeaveOperationResult> CancelRecordedAsync(
        Guid id,
        Guid hrAdminUserId,
        CancellationToken cancellationToken)
    {
        if (await repository.FindEmployeeIdAsync(id, cancellationToken) is not { } employeeId)
        {
            return LeaveOperationResult.NotFound();
        }

        var result = await transactions.RunAsync(async token =>
        {
            var profile = await repository.LockEmployeeProfileAsync(employeeId, token);
            var leaveRequest = await repository.LockLeaveRequestAsync(id, token);
            if (profile is null || leaveRequest is null)
            {
                return LeaveOperationResult.NotFound();
            }

            if (leaveRequest is not { RecordedByUserId: not null, Status: LeaveRequestStatus.Approved })
            {
                return LeaveOperationResult.Conflict(NotRecorded);
            }

            var now = DateTime.UtcNow;
            profile.GiveLeaveBack(leaveRequest, new BalanceChangeSource(hrAdminUserId, now, id));
            leaveRequest.Status = LeaveRequestStatus.Cancelled;
            leaveRequest.UpdatedAt = now;
            AddActivityLog(
                hrAdminUserId,
                ActivityAction.LeaveCancelled,
                $"HR admin cancelled recorded {leaveRequest.LeaveType} leave from {leaveRequest.StartDate:yyyy-MM-dd} to {leaveRequest.EndDate:yyyy-MM-dd} of {profile.FullName}.",
                leaveRequest.Id,
                now);
            outbox.Add(LeaveEvent.From(leaveRequest, LeaveEventType.RecordCancelled, now));

            await repository.SaveChangesAsync(token);
            return LeaveOperationResult.Success();
        }, cancellationToken);

        metrics.Operation("cancel_record", result.Status);
        return result;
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

            var now = DateTime.UtcNow;
            profile.GiveLeaveBack(leaveRequest, new BalanceChangeSource(employeeId, now, id));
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

    /// <summary>
    /// Asks the manager, or HR when there is none, to cancel approved leave. It stays approved until they agree.
    /// </summary>
    public async Task<LeaveOperationResult> RequestCancellationAsync(
        Guid id,
        Guid employeeId,
        string reason,
        CancellationToken cancellationToken)
    {
        var hrAdmins = await users.ListActiveUserIdsAsync(UserRole.HRAdmin, cancellationToken);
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
            foreach (var recipient in profile.ManagerId is { } managerId ? [managerId] : hrAdmins)
            {
                outbox.Add(LeaveEvent.From(
                    leaveRequest, LeaveEventType.CancellationRequested, now, recipient, type?.ThaiName));
            }

            await repository.SaveChangesAsync(token);
            return LeaveOperationResult.Success();
        }, cancellationToken);

        metrics.Operation("request_cancellation", result.Status);
        return result;
    }

    /// <summary>Cancels approved leave for the employee who asked for it, and returns the days.</summary>
    public Task<LeaveOperationResult> ApproveCancellationAsync(
        Guid id,
        Guid deciderId,
        UserRole role,
        uint? version,
        CancellationToken cancellationToken)
    {
        return DecideAsync("approve_cancellation", id, deciderId, role, version, CheckCancellation, (profile, leaveRequest, now) =>
        {
            profile.GiveLeaveBack(leaveRequest, new BalanceChangeSource(deciderId, now, id));
            leaveRequest.Status = LeaveRequestStatus.Cancelled;
            AddActivityLog(
                deciderId,
                ActivityAction.LeaveCancelled,
                $"{Title(role)} cancelled approved {leaveRequest.LeaveType} leave from {leaveRequest.StartDate:yyyy-MM-dd} to {leaveRequest.EndDate:yyyy-MM-dd} for the employee.",
                leaveRequest.Id,
                now);
            return LeaveEventType.CancellationApproved;
        }, cancellationToken, (leaveRequest, _) => Task.FromResult(
            HasStarted(leaveRequest) ? LeaveOperationResult.Conflict(LeaveStarted) : null));
    }

    /// <summary>The leave stays approved, and the employee may ask again.</summary>
    public Task<LeaveOperationResult> DeclineCancellationAsync(
        Guid id,
        Guid deciderId,
        UserRole role,
        uint? version,
        CancellationToken cancellationToken)
    {
        return DecideAsync("decline_cancellation", id, deciderId, role, version, CheckCancellation, (_, leaveRequest, now) =>
        {
            leaveRequest.CancellationRequestedAt = null;
            leaveRequest.CancellationReason = null;
            AddActivityLog(
                deciderId,
                ActivityAction.CancellationDeclined,
                $"{Title(role)} declined to cancel approved {leaveRequest.LeaveType} leave from {leaveRequest.StartDate:yyyy-MM-dd} to {leaveRequest.EndDate:yyyy-MM-dd}.",
                leaveRequest.Id,
                now);
            return LeaveEventType.CancellationDeclined;
        }, cancellationToken);
    }

    /// <summary>
    /// Approves the version the manager looked at, or without one whatever the request says now. Long leave stays pending
    /// after the manager when the leave policy wants HR to approve it too.
    /// </summary>
    public async Task<LeaveOperationResult> ApproveAsync(
        Guid id,
        Guid deciderId,
        UserRole role,
        uint? version,
        CancellationToken cancellationToken)
    {
        var policy = await policies.GetAsync(cancellationToken);
        var hrAdmins = role == UserRole.Manager && policy.SecondApprovalDays > 0
            ? await users.ListActiveUserIdsAsync(UserRole.HRAdmin, cancellationToken)
            : [];
        var leaveTypes = (await types.ListAsync(cancellationToken)).ToDictionary(type => type.Name, type => type.ThaiName);
        return await DecideAsync("approve", id, deciderId, role, version, CheckApproval, (_, leaveRequest, now) =>
        {
            if (role == UserRole.Manager && policy.NeedsSecondApproval(leaveRequest.Days))
            {
                leaveRequest.ManagerApprovedAt = now;
                AddActivityLog(
                    deciderId,
                    ActivityAction.LeaveForwardedToHr,
                    $"Manager approved leave request from {leaveRequest.StartDate:yyyy-MM-dd} to {leaveRequest.EndDate:yyyy-MM-dd}, which HR has to approve too.",
                    leaveRequest.Id,
                    now);
                foreach (var hrAdmin in hrAdmins)
                {
                    outbox.Add(LeaveEvent.From(
                        leaveRequest, LeaveEventType.SecondApprovalNeeded, now, hrAdmin,
                        leaveTypes.GetValueOrDefault(leaveRequest.LeaveType)));
                }

                return LeaveEventType.ForwardedToHr;
            }

            leaveRequest.Status = LeaveRequestStatus.Approved;
            AddActivityLog(
                deciderId,
                ActivityAction.LeaveApproved,
                $"{Title(role)} approved leave request from {leaveRequest.StartDate:yyyy-MM-dd} to {leaveRequest.EndDate:yyyy-MM-dd}.",
                leaveRequest.Id,
                now);
            return LeaveEventType.Approved;
        }, cancellationToken, CheckAttachmentAsync);

        string? CheckApproval(LeaveRequest leaveRequest) => leaveRequest switch
        {
            { Status: not LeaveRequestStatus.Pending } => "Request cannot be approved in current state",
            { ManagerApprovedAt: not null } when role == UserRole.Manager => WaitsForHr,
            _ => null
        };
    }

    /// <summary>Approves one after the other, each in its own transaction, so one that is refused stops no other.</summary>
    public async Task<IReadOnlyList<(Guid Id, LeaveOperationResult Result)>> ApproveManyAsync(
        IReadOnlyCollection<ApproveLeaveRequest> requests,
        Guid deciderId,
        UserRole role,
        CancellationToken cancellationToken)
    {
        var results = new List<(Guid, LeaveOperationResult)>();
        foreach (var request in requests.DistinctBy(request => request.Id))
        {
            results.Add((
                request.Id, await ApproveAsync(request.Id, deciderId, role, request.Version, cancellationToken)));
        }

        return results;
    }

    /// <summary>Rejects the version the manager looked at, or without one whatever the request says now.</summary>
    public Task<LeaveOperationResult> RejectAsync(
        Guid id,
        Guid deciderId,
        UserRole role,
        string rejectionReason,
        uint? version,
        CancellationToken cancellationToken)
    {
        return DecideAsync("reject", id, deciderId, role, version, CheckPending("Request cannot be rejected in current state"), (profile, leaveRequest, now) =>
        {
            profile.GiveLeaveBack(leaveRequest, new BalanceChangeSource(deciderId, now, id));
            leaveRequest.Status = LeaveRequestStatus.Rejected;
            leaveRequest.RejectionReason = rejectionReason;
            AddActivityLog(
                deciderId,
                ActivityAction.LeaveRejected,
                $"{Title(role)} rejected leave request from {leaveRequest.StartDate:yyyy-MM-dd} to {leaveRequest.EndDate:yyyy-MM-dd}: {rejectionReason}",
                leaveRequest.Id,
                now);
            return LeaveEventType.Rejected;
        }, cancellationToken);
    }

    private async Task<LeaveOperationResult> DecideAsync(
        string operation,
        Guid id,
        Guid deciderId,
        UserRole role,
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

        // Whether HR decides depends on the request, so that is checked with the lock
        if (role != UserRole.HRAdmin && !await IsManagerAsync(employeeId, deciderId, role, cancellationToken))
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

            if (role == UserRole.HRAdmin && !IsForHr(profile, leaveRequest))
            {
                return LeaveOperationResult.Forbidden();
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
        EmployeeProfile employee,
        DateOnly startDate,
        DateOnly endDate,
        IReadOnlySet<DateOnly> holidays,
        CancellationToken cancellationToken)
    {
        if (team?.MaxAwayPerDay is not { } maxAwayPerDay)
        {
            return null;
        }

        var away = await teams.ListAwayAsync(team.UserId, startDate, endDate, employee.UserId, cancellationToken);
        return TeamCalendar.FirstFullDay(
            away, startDate, endDate, maxAwayPerDay, holidays, employee.WorkingDays) is { } day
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

    /// <summary>
    /// HR decides where nobody else can: about managers, and employees without one. And about long leave that the manager
    /// has approved, but not about cancelling it later.
    /// </summary>
    private static bool IsForHr(EmployeeProfile profile, LeaveRequest leaveRequest)
    {
        return profile.ManagerId is null
               || leaveRequest is { ManagerApprovedAt: not null, CancellationRequestedAt: null };
    }

    private async Task<bool> IsManagerAsync(
        Guid employeeId,
        Guid deciderId,
        UserRole role,
        CancellationToken cancellationToken)
    {
        return role == UserRole.Manager
               && await repository.IsManagerOfEmployeeAsync(deciderId, employeeId, cancellationToken);
    }

    private static bool TryCharge(
        EmployeeProfile profile,
        LeaveTypeDefinition type,
        IReadOnlyDictionary<int, decimal> chargedDays,
        DateOnly lastDay,
        BalanceChangeSource source,
        out CarriedOverDays? carriedOver,
        out Dictionary<Guid, decimal> compensatoryDays)
    {
        compensatoryDays = [];
        if (type.Name != LeaveType.Compensatory)
        {
            return profile.TryTakeLeave(type, chargedDays, source, out carriedOver);
        }

        carriedOver = null;
        if (profile.TryTakeCompensatoryDays(chargedDays.Values.Sum(), lastDay, source) is not { } taken)
        {
            return false;
        }

        compensatoryDays = taken;
        return true;
    }

    /// <summary>Types that take no place in the team, such as sick leave, are always possible.</summary>
    private async Task<LeaveOperationResult<LeaveRequestResponse>?> FindBlockedDayAsync(
        LeaveTypeDefinition type,
        EmployeeProfile employee,
        DateOnly startDate,
        DateOnly endDate,
        IReadOnlySet<DateOnly> holidays,
        CancellationToken cancellationToken)
    {
        if (!type.CountsForTeamLimit)
        {
            return null;
        }

        var periods = await blockedPeriods.ListBetweenAsync(startDate, endDate, employee.Department, cancellationToken);
        return BlockedPeriodService.FirstBlockedDay(periods, startDate, endDate, holidays, employee.WorkingDays) is var (day, reason)
            ? LeaveOperationResult<LeaveRequestResponse>.Conflict($"{LeaveBlocked}{day:yyyy-MM-dd}: {reason}")
            : null;
    }

    private async Task<int> CountCommentsAsync(Guid leaveRequestId, CancellationToken cancellationToken)
    {
        return (await comments.CountAsync([leaveRequestId], cancellationToken)).GetValueOrDefault(leaveRequestId);
    }

    private static string Title(UserRole role) => role == UserRole.HRAdmin ? "HR admin" : "Manager";

    private static bool IsSame(IReadOnlyDictionary<int, decimal> one, IReadOnlyDictionary<int, decimal> other)
    {
        return one.Count == other.Count && !one.Except(other).Any();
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

    internal static string CreateIdempotencyKey(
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
        int attachmentCount,
        int commentCount)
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
            request.CancellationReason,
            request.RecordedByUserId is not null,
            request.Status == LeaveRequestStatus.Pending ? request.ManagerApprovedAt : null,
            commentCount);
    }
}
