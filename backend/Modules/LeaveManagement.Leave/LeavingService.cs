using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Data;
using LeaveManagement.Shared.Messaging;

namespace LeaveManagement.Leave;

/// <summary>Sets the last working day. <see cref="LeaveMaintenanceService"/> closes the account when it is over.</summary>
internal sealed class LeavingService(
    ILeaveRequestRepository repository,
    ITeamRepository teams,
    IUserDirectory users,
    IOutbox outbox,
    ITransactionRunner transactions,
    LeaveMetrics metrics) : ILeavingService
{
    public async Task<(LastWorkingDayResponse? Result, string? Error)> SetLastWorkingDayAsync(
        Guid hrAdminUserId,
        Guid userId,
        SetLastWorkingDayRequest request,
        CancellationToken cancellationToken)
    {
        if (await users.FindUserAsync(userId, cancellationToken) is not { } user)
        {
            return (null, null);
        }

        if (user.Role == UserRole.HRAdmin)
        {
            return (null, "HR admins have no last working day. Deactivate the account instead.");
        }

        if (!user.IsActive)
        {
            return (null, "This account is deactivated.");
        }

        var now = DateTime.UtcNow;
        if (request.LastWorkingDay < DateOnly.FromDateTime(now))
        {
            return (null, "The last working day cannot be in the past.");
        }

        Guid? replacementId = null;
        if (request.LastWorkingDay is not null
            && user.Role == UserRole.Manager
            && !string.IsNullOrWhiteSpace(request.ReplacementManagerUsername))
        {
            var replacement = await users.FindManagerByUsernameAsync(
                request.ReplacementManagerUsername.Trim(), cancellationToken);
            if (replacement is null || replacement.Id == userId)
            {
                return (null, "Manager username was not found.");
            }

            replacementId = replacement.Id;
        }

        var result = await transactions.RunAsync(async token =>
        {
            if (await repository.LockEmployeeProfileAsync(userId, token) is not { } profile)
            {
                return null;
            }

            var (cancelled, shortened) = request.LastWorkingDay is { } lastDay
                ? await EndLeaveAsync(hrAdminUserId, profile, lastDay, now, token)
                : (0, 0);
            profile.SetLastWorkingDay(request.LastWorkingDay, new BalanceChangeSource(hrAdminUserId, now));
            profile.ReplacementManagerId = replacementId;
            AddLog(
                hrAdminUserId,
                ActivityAction.LastWorkingDayChanged,
                request.LastWorkingDay is { } day
                    ? $"HR admin set the last working day of {profile.FullName} to {day:yyyy-MM-dd}."
                    : $"HR admin removed the last working day of {profile.FullName}.",
                now);
            await repository.SaveChangesAsync(token);
            return new LastWorkingDayResponse(
                profile.LastWorkingDay, cancelled, shortened, profile.AnnualLeaveBalance, profile.LeavingDaysTooMany);
        }, cancellationToken);
        if (result is not null)
        {
            metrics.Operation(
                "end_with_last_day", LeaveOperationStatus.Success, result.CancelledRequests + result.ShortenedRequests);
        }

        return (result, null);
    }

    private async Task<(int Cancelled, int Shortened)> EndLeaveAsync(
        Guid hrAdminUserId,
        EmployeeProfile profile,
        DateOnly lastDay,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var requests = await repository.LockActiveAfterAsync(profile.UserId, lastDay, cancellationToken);
        if (requests.Count == 0)
        {
            return (0, 0);
        }

        var holidays = await teams.ListHolidayDatesAsync(lastDay, requests.Max(request => request.EndDate), cancellationToken);
        var cancelled = 0;
        foreach (var request in requests)
        {
            var source = new BalanceChangeSource(hrAdminUserId, now, request.Id);
            var period = $"{request.LeaveType} leave of {profile.FullName} from {request.StartDate:yyyy-MM-dd} to {request.EndDate:yyyy-MM-dd}";
            request.UpdatedAt = now;
            if (request.StartDate > lastDay)
            {
                profile.GiveLeaveBack(request, source);
                request.Status = LeaveRequestStatus.Cancelled;
                cancelled++;
                AddLog(
                    hrAdminUserId,
                    ActivityAction.LeaveCancelled,
                    $"The last working day is before {period}, which was cancelled.",
                    now,
                    request.Id);
                outbox.Add(LeaveEvent.From(request, LeaveEventType.CancelledAfterLastDay, now));
                continue;
            }

            profile.GiveDaysBack(
                request,
                request.DaysAfter(lastDay, holidays, profile.BalanceYear),
                BalanceChangeReason.LeaveReturned,
                source);
            request.EndDate = lastDay;
            request.IdempotencyKey = LeaveRequestService.CreateIdempotencyKey(
                request.EmployeeId, request.LeaveType, request.StartDate, lastDay, request.HalfDay);
            AddLog(
                hrAdminUserId,
                ActivityAction.LeaveUpdated,
                $"{period} now ends on the last working day, {lastDay:yyyy-MM-dd}.",
                now,
                request.Id);
            outbox.Add(LeaveEvent.From(request, LeaveEventType.ShortenedToLastDay, now));
        }

        return (cancelled, requests.Count - cancelled);
    }

    private void AddLog(Guid actorUserId, ActivityAction action, string message, DateTime at, Guid? leaveRequestId = null)
    {
        repository.AddActivityLog(new ActivityLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = actorUserId,
            Action = action,
            Message = message,
            CreatedAt = at,
            LeaveRequestId = leaveRequestId
        });
    }
}
