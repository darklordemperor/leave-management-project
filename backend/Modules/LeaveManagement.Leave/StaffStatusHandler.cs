using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Messaging;

namespace LeaveManagement.Leave;

/// <summary>
/// Leaves nothing behind when somebody is deactivated: nobody decides about requests of somebody who is gone, and no team
/// waits for a manager who cannot sign in. Approved leave stays, because it is the record of what was agreed.
/// </summary>
internal sealed class StaffStatusHandler(
    ILeaveRequestRepository repository,
    IDelegationRepository delegations,
    IOutbox outbox) : IUserStatusHandler
{
    public const string TeamNeedsManager = "This manager has a team. Choose the manager who takes it over.";

    public async Task<string?> HandleAsync(UserStatusChange change, CancellationToken cancellationToken)
    {
        if (!change.IsActive)
        {
            switch (change.Role)
            {
                case UserRole.Employee:
                    await CancelPendingAsync(change, cancellationToken);
                    break;
                case UserRole.Manager when !await TryHandOverTeamAsync(change, cancellationToken):
                    return TeamNeedsManager;
                case UserRole.Manager:
                    // The profile is locked with those of the team
                    await CancelPendingAsync(change, cancellationToken);
                    break;
            }
        }

        AddLog(
            change,
            change.IsActive ? ActivityAction.UserReactivated : ActivityAction.UserDeactivated,
            $"HR admin {(change.IsActive ? "reactivated" : "deactivated")} the account {change.Username}.");
        return null;
    }

    private async Task CancelPendingAsync(UserStatusChange change, CancellationToken cancellationToken)
    {
        var profile = await repository.LockEmployeeProfileAsync(change.UserId, cancellationToken);
        foreach (var request in await repository.LockPendingAsync(change.UserId, cancellationToken))
        {
            profile?.GiveLeaveBack(request, new BalanceChangeSource(change.ActorUserId, change.ChangedAt, request.Id));
            request.Status = LeaveRequestStatus.Cancelled;
            request.UpdatedAt = change.ChangedAt;
            AddLog(
                change,
                ActivityAction.LeaveCancelled,
                $"HR admin deactivated the account, which cancelled {request.LeaveType} leave from {request.StartDate:yyyy-MM-dd} to {request.EndDate:yyyy-MM-dd}.",
                request.Id);
            outbox.Add(LeaveEvent.From(request, LeaveEventType.Cancelled, change.ChangedAt));
        }
    }

    private async Task<bool> TryHandOverTeamAsync(UserStatusChange change, CancellationToken cancellationToken)
    {
        var team = (await repository.LockTeamProfilesAsync(change.UserId, cancellationToken))
            .Where(profile => profile.UserId != change.UserId)
            .ToList();
        if (team.Count > 0 && change.ReplacementManagerId is null)
        {
            return false;
        }

        foreach (var profile in team)
        {
            profile.ManagerId = change.ReplacementManagerId;
            AddLog(
                change,
                ActivityAction.EmployeeManagerChanged,
                $"HR admin assigned {profile.FullName} to manager {change.ReplacementManagerUsername}.");
        }

        await delegations.DeleteFromDayAsync(
            change.UserId, DateOnly.FromDateTime(change.ChangedAt), cancellationToken);
        return true;
    }

    private void AddLog(UserStatusChange change, ActivityAction action, string message, Guid? leaveRequestId = null)
    {
        repository.AddActivityLog(new ActivityLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = change.ActorUserId,
            Action = action,
            Message = message,
            CreatedAt = change.ChangedAt,
            LeaveRequestId = leaveRequestId
        });
    }
}
