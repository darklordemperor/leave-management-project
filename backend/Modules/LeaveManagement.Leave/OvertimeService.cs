using System.Globalization;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Api;
using LeaveManagement.Shared.Data;
using LeaveManagement.Shared.Messaging;

namespace LeaveManagement.Leave;

/// <summary>Time off for overtime: the employee asks, and who approves leave approves it.</summary>
internal sealed class OvertimeService(
    IOvertimeRepository repository,
    ILeaveRequestRepository requests,
    ILeavePolicyRepository policies,
    IUserDirectory users,
    IOutbox outbox,
    ITransactionRunner transactions,
    LeaveMetrics metrics)
{
    public const string InvalidDays = "Ask for half a day or one day";
    public const string AlreadyAsked = "You already asked for time off for this day";
    public const string NotPending = "This request was decided or cancelled already";
    public static readonly string InvalidDay = $"The overtime must be in the last {OvertimeRequest.MaxAgeDays} days";
    public static readonly string InvalidReason =
        $"Write what the work was, in at most {LeaveRequest.MaxReasonLength} characters";

    public async Task<Page<OvertimeResponse>> ListAsync(
        Guid userId,
        UserRole role,
        bool toDecide,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var found = toDecide
            ? await repository.ListToDecideAsync(role == UserRole.HRAdmin ? null : userId, page, cancellationToken)
            : await repository.ListOwnAsync(userId, page, cancellationToken);
        var names = await requests.ListEmployeeNamesAsync(
            [.. found.Select(request => request.EmployeeId).Distinct()], cancellationToken);
        return Page<OvertimeResponse>.From(
            [.. found.Select(request => ToResponse(request, names.GetValueOrDefault(request.EmployeeId, "")))],
            page.Limit,
            request => new PageCursor(request.CreatedAt, request.Id));
    }

    public async Task<CompensatoryBalanceResponse> GetBalanceAsync(Guid userId, CancellationToken cancellationToken)
    {
        // The job that takes expired days runs once an hour
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var left = (await repository.ListDaysAsync(userId, cancellationToken))
            .Where(day => day.DaysLeft > 0 && day.ExpiresOn >= today)
            .GroupBy(day => day.ExpiresOn)
            .OrderBy(group => group.Key)
            .Select(group => new ExpiringDays(group.Key, group.Sum(day => day.DaysLeft)))
            .ToList();
        return new CompensatoryBalanceResponse(left.Sum(day => day.Days), left);
    }

    public async Task<LeaveOperationResult<OvertimeResponse>> CreateAsync(
        Guid employeeId,
        CreateOvertimeRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Days is not (0.5m or OvertimeRequest.MaxDays))
        {
            return LeaveOperationResult<OvertimeResponse>.BadRequest(InvalidDays);
        }

        // Somewhere it is tomorrow already
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (request.WorkedOn > today.AddDays(1) || request.WorkedOn < today.AddDays(-OvertimeRequest.MaxAgeDays))
        {
            return LeaveOperationResult<OvertimeResponse>.BadRequest(InvalidDay);
        }

        if (request.Reason?.Trim() is not { Length: > 0 and <= LeaveRequest.MaxReasonLength } reason)
        {
            return LeaveOperationResult<OvertimeResponse>.BadRequest(InvalidReason);
        }

        var hrAdmins = await users.ListActiveUserIdsAsync(UserRole.HRAdmin, cancellationToken);
        var result = await transactions.RunAsync(async token =>
        {
            // With the lock, so that the same day cannot be asked for twice at the same moment
            if (await requests.LockEmployeeProfileAsync(employeeId, token) is not { } profile)
            {
                return LeaveOperationResult<OvertimeResponse>.Forbidden();
            }

            if (await repository.ExistsAsync(employeeId, request.WorkedOn, token))
            {
                return LeaveOperationResult<OvertimeResponse>.Conflict(AlreadyAsked);
            }

            var now = DateTime.UtcNow;
            var overtime = new OvertimeRequest
            {
                Id = Guid.CreateVersion7(),
                EmployeeId = employeeId,
                WorkedOn = request.WorkedOn,
                Days = request.Days,
                Reason = reason,
                CreatedAt = now,
                UpdatedAt = now
            };
            repository.Add(overtime);
            AddLog(employeeId, ActivityAction.OvertimeRequested, $"Employee asked for {Describe(overtime)}.", now);
            foreach (var recipient in profile.ManagerId is { } managerId ? [managerId] : hrAdmins)
            {
                outbox.Add(ToEvent(overtime, LeaveEventType.OvertimeRequested, now, recipient));
            }

            await requests.SaveChangesAsync(token);
            return LeaveOperationResult<OvertimeResponse>.Success(ToResponse(overtime, profile.FullName));
        }, cancellationToken);

        metrics.Operation("overtime_create", result.Status);
        return result;
    }

    public async Task<LeaveOperationResult> CancelAsync(Guid id, Guid employeeId, CancellationToken cancellationToken)
    {
        if (await repository.FindEmployeeIdAsync(id, cancellationToken) != employeeId)
        {
            return LeaveOperationResult.NotFound();
        }

        return await ChangeAsync("overtime_cancel", id, employeeId, (_, overtime, now) =>
        {
            overtime.Status = OvertimeStatus.Cancelled;
            AddLog(employeeId, ActivityAction.OvertimeCancelled, $"Employee cancelled the request for {Describe(overtime)}.", now);
            return null;
        }, cancellationToken);
    }

    public async Task<LeaveOperationResult> ApproveAsync(
        Guid id,
        Guid deciderId,
        UserRole role,
        CancellationToken cancellationToken)
    {
        var validFor = (await policies.GetAsync(cancellationToken)).CompensatoryDaysValidFor;
        return await DecideAsync("overtime_approve", id, deciderId, role, (profile, overtime, now) =>
        {
            var expiresOn = DateOnly.FromDateTime(now).AddDays(validFor);
            overtime.Status = OvertimeStatus.Approved;
            overtime.ExpiresOn = expiresOn;
            profile.AddCompensatoryDays(overtime.Id, overtime.Days, expiresOn, new BalanceChangeSource(deciderId, now));
            AddLog(
                deciderId,
                ActivityAction.OvertimeApproved,
                $"{Title(role)} approved {Describe(overtime)} of {profile.FullName}, until {expiresOn:yyyy-MM-dd}.",
                now);
            return LeaveEventType.OvertimeApproved;
        }, cancellationToken);
    }

    public Task<LeaveOperationResult> RejectAsync(
        Guid id,
        Guid deciderId,
        UserRole role,
        string reason,
        CancellationToken cancellationToken)
    {
        return DecideAsync("overtime_reject", id, deciderId, role, (profile, overtime, now) =>
        {
            overtime.Status = OvertimeStatus.Rejected;
            overtime.RejectionReason = reason;
            AddLog(
                deciderId,
                ActivityAction.OvertimeRejected,
                $"{Title(role)} rejected {Describe(overtime)} of {profile.FullName}: {reason}",
                now);
            return LeaveEventType.OvertimeRejected;
        }, cancellationToken);
    }

    private async Task<LeaveOperationResult> DecideAsync(
        string operation,
        Guid id,
        Guid deciderId,
        UserRole role,
        Func<EmployeeProfile, OvertimeRequest, DateTime, LeaveEventType?> decide,
        CancellationToken cancellationToken)
    {
        if (await repository.FindEmployeeIdAsync(id, cancellationToken) is not { } employeeId)
        {
            return LeaveOperationResult.NotFound();
        }

        return role == UserRole.Manager
               && !await requests.IsManagerOfEmployeeAsync(deciderId, employeeId, cancellationToken)
            ? LeaveOperationResult.Forbidden()
            : await ChangeAsync(operation, id, employeeId, decide, cancellationToken, onlyWithoutManager: role == UserRole.HRAdmin);
    }

    private async Task<LeaveOperationResult> ChangeAsync(
        string operation,
        Guid id,
        Guid employeeId,
        Func<EmployeeProfile, OvertimeRequest, DateTime, LeaveEventType?> change,
        CancellationToken cancellationToken,
        bool onlyWithoutManager = false)
    {
        var result = await transactions.RunAsync(async token =>
        {
            var profile = await requests.LockEmployeeProfileAsync(employeeId, token);
            var overtime = await repository.LockAsync(id, token);
            if (profile is null || overtime is null)
            {
                return LeaveOperationResult.NotFound();
            }

            if (onlyWithoutManager && profile.ManagerId is not null)
            {
                return LeaveOperationResult.Forbidden();
            }

            if (overtime.Status != OvertimeStatus.Pending)
            {
                return LeaveOperationResult.Conflict(NotPending);
            }

            var now = DateTime.UtcNow;
            overtime.UpdatedAt = now;
            if (change(profile, overtime, now) is { } happened)
            {
                outbox.Add(ToEvent(overtime, happened, now));
            }

            await requests.SaveChangesAsync(token);
            return LeaveOperationResult.Success();
        }, cancellationToken);

        metrics.Operation(operation, result.Status);
        return result;
    }

    private void AddLog(Guid actorUserId, ActivityAction action, string message, DateTime now)
    {
        requests.AddActivityLog(new ActivityLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = actorUserId,
            Action = action,
            Message = message,
            CreatedAt = now
        });
    }

    private static LeaveEvent ToEvent(OvertimeRequest overtime, LeaveEventType type, DateTime now, Guid? recipient = null)
    {
        return new LeaveEvent(
            Guid.CreateVersion7(),
            type,
            Guid.Empty,
            overtime.EmployeeId,
            LeaveType.Compensatory,
            overtime.WorkedOn,
            overtime.ExpiresOn ?? overtime.WorkedOn,
            0,
            overtime.RejectionReason,
            now,
            recipient,
            OvertimeDays: overtime.Days);
    }

    private static string Title(UserRole role) => role == UserRole.HRAdmin ? "HR admin" : "Manager";

    private static string Describe(OvertimeRequest overtime)
    {
        return string.Create(
            CultureInfo.InvariantCulture, $"{overtime.Days:0.#} days off for overtime on {overtime.WorkedOn:yyyy-MM-dd}");
    }

    private static OvertimeResponse ToResponse(OvertimeRequest request, string employeeName)
    {
        return new OvertimeResponse(
            request.Id,
            request.EmployeeId,
            employeeName,
            request.WorkedOn,
            request.Days,
            request.Reason,
            request.Status.ToString(),
            request.RejectionReason,
            request.ExpiresOn,
            request.CreatedAt);
    }
}
