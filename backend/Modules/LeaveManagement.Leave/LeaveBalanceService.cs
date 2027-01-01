using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Leave;

internal sealed class LeaveBalanceService(ILeaveBalanceRepository repository, IUserDirectory users)
{
    public async Task<Page<LeaveBalanceChangeResponse>?> ListChangesAsync(
        Guid userId,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        if (await repository.ListChangesAsync(userId, page, cancellationToken) is not { } changes)
        {
            return null;
        }

        var usernames = await users.GetUsernamesAsync(
            [.. changes.Select(change => change.ActorUserId).Distinct()], cancellationToken);
        return Page<LeaveBalanceChangeResponse>.From(
            [.. changes.Select(change => new LeaveBalanceChangeResponse(
                change.Id,
                change.CreatedAt,
                change.Year,
                change.LeaveType,
                change.Days,
                change.DaysLeft,
                change.Reason.ToString(),
                usernames.GetValueOrDefault(change.ActorUserId, "system"),
                change.LeaveRequestId))],
            page.Limit,
            change => new PageCursor(change.CreatedAt, change.Id));
    }
}
