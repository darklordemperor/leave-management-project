using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Messaging;

namespace LeaveManagement.Leave;

/// <summary>
/// Leaves nothing behind when somebody is deactivated: nobody decides about requests of somebody who is gone, and no team
/// waits for a manager who cannot sign in. Approved leave stays, because it is the record of what was agreed. A manager
/// who becomes an employee gives the team away too.
/// </summary>
internal sealed class StaffStatusHandler(
    ILeaveRequestRepository repository,
    ITeamRepository teams,
    IDelegationRepository delegations,
    IOvertimeRepository overtime,
    IOutbox outbox) : IUserStatusHandler, IUserRoleHandler
{
    public const string TeamNeedsManager = "This manager has a team. Choose the manager who takes it over.";

    public async Task<string?> HandleAsync(UserStatusChange change, CancellationToken cancellationToken)
    {
        var source = new BalanceChangeSource(change.ActorUserId, change.ChangedAt);
        if (change.IsActive)
        {
            // Otherwise the account would close again at once
            if (await repository.LockEmployeeProfileAsync(change.UserId, cancellationToken) is { LastWorkingDay: not null } profile)
            {
                profile.SetLastWorkingDay(null, source);
            }
        }
        else if (change.Role != UserRole.HRAdmin)
        {
            // Locks the profile of the manager with those of the team
            if (change.Role == UserRole.Manager
                && !await TryHandOverTeamAsync(
                    change.UserId, change.ReplacementManagerId, change.ReplacementManagerUsername, change.LastDayIsOver, source,
                    cancellationToken))
            {
                return TeamNeedsManager;
            }

            await CancelPendingAsync(change, source, cancellationToken);
        }

        AddLog(
            source,
            change.IsActive ? ActivityAction.UserReactivated : ActivityAction.UserDeactivated,
            change.LastDayIsOver
                ? $"The account {change.Username} was closed after the last working day."
                : $"HR admin {(change.IsActive ? "reactivated" : "deactivated")} the account {change.Username}.");
        return null;
    }

    /// <summary>Balances and requests stay. HR decides about the leave of managers.</summary>
    public async Task<string?> HandleAsync(UserRoleChange change, CancellationToken cancellationToken)
    {
        var source = new BalanceChangeSource(change.ActorUserId, change.ChangedAt);
        var isManagerNow = change.Role == UserRole.Manager;
        if (!isManagerNow
            && !await TryHandOverTeamAsync(
                change.UserId, change.ReplacementManagerId, change.ReplacementManagerUsername, canBeWithoutManager: false, source,
                cancellationToken))
        {
            return TeamNeedsManager;
        }

        var profile = await repository.LockEmployeeProfileAsync(change.UserId, cancellationToken)
                      ?? throw new InvalidOperationException($"User {change.UserId} has no employee profile.");
        var managerProfile = await teams.LockManagerProfileAsync(change.UserId, cancellationToken);
        profile.ManagerId = change.ManagerId;
        if (isManagerNow && managerProfile is null)
        {
            teams.AddManagerProfile(new ManagerProfile
            {
                Id = Guid.NewGuid(),
                UserId = profile.UserId,
                FirstName = profile.FirstName,
                LastName = profile.LastName,
                Department = profile.Department
            });
        }
        else if (!isManagerNow && managerProfile is not null)
        {
            teams.RemoveManagerProfile(managerProfile);
        }

        AddLog(
            source,
            ActivityAction.UserRoleChanged,
            $"HR admin made {profile.FullName} {(isManagerNow ? "a manager" : "an employee")}.");
        return null;
    }

    private async Task CancelPendingAsync(UserStatusChange change, BalanceChangeSource source, CancellationToken cancellationToken)
    {
        var profile = await repository.LockEmployeeProfileAsync(change.UserId, cancellationToken);
        if (profile?.LastWorkingDay is not null)
        {
            profile.IsAccountClosed = true;
        }

        foreach (var request in await repository.LockPendingAsync(change.UserId, cancellationToken))
        {
            profile?.GiveLeaveBack(request, source with { LeaveRequestId = request.Id });
            request.Status = LeaveRequestStatus.Cancelled;
            request.UpdatedAt = change.ChangedAt;
            AddLog(
                source,
                ActivityAction.LeaveCancelled,
                $"HR admin deactivated the account, which cancelled {request.LeaveType} leave from {request.StartDate:yyyy-MM-dd} to {request.EndDate:yyyy-MM-dd}.",
                request.Id);
            outbox.Add(LeaveEvent.From(request, LeaveEventType.Cancelled, change.ChangedAt));
        }

        foreach (var request in await overtime.LockPendingAsync(change.UserId, cancellationToken))
        {
            request.Status = OvertimeStatus.Cancelled;
            request.UpdatedAt = change.ChangedAt;
        }
    }

    private async Task<bool> TryHandOverTeamAsync(
        Guid managerId,
        Guid? replacementId,
        string? replacementUsername,
        bool canBeWithoutManager,
        BalanceChangeSource source,
        CancellationToken cancellationToken)
    {
        var team = (await repository.LockTeamProfilesAsync(managerId, cancellationToken))
            .Where(profile => profile.UserId != managerId)
            .ToList();
        if (team.Count > 0 && replacementId is null && !canBeWithoutManager)
        {
            return false;
        }

        foreach (var profile in team)
        {
            profile.ManagerId = replacementId;
            AddLog(
                source,
                ActivityAction.EmployeeManagerChanged,
                replacementId is null
                    ? $"{profile.FullName} has no manager since the last working day of the manager."
                    : $"HR admin assigned {profile.FullName} to manager {replacementUsername}.");
        }

        await delegations.DeleteFromDayAsync(managerId, DateOnly.FromDateTime(source.At), cancellationToken);
        return true;
    }

    private void AddLog(BalanceChangeSource source, ActivityAction action, string message, Guid? leaveRequestId = null)
    {
        repository.AddActivityLog(new ActivityLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = source.ActorUserId,
            Action = action,
            Message = message,
            CreatedAt = source.At,
            LeaveRequestId = leaveRequestId
        });
    }
}
