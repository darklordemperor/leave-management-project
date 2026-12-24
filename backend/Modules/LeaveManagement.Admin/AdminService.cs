using LeaveManagement.Admin.Contracts;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Admin;

internal sealed class AdminService(IUserDirectory users, IStaffDirectory staff)
{
    public async Task<IReadOnlyList<AdminUserResponse>> ListUsersAsync(CancellationToken cancellationToken)
    {
        var allUsers = await users.ListUsersAsync(cancellationToken);
        var profiles = (await staff.ListStaffAsync(cancellationToken)).ToDictionary(member => member.UserId);
        var usernames = allUsers.ToDictionary(user => user.Id, user => user.Username);

        return
        [
            .. allUsers.Select(user =>
            {
                var profile = profiles.GetValueOrDefault(user.Id);
                return new AdminUserResponse(
                    user.Id,
                    user.Username,
                    user.Role.ToString(),
                    profile?.FirstName,
                    profile?.LastName,
                    profile?.Department,
                    profile?.ManagerId is { } managerId ? usernames.GetValueOrDefault(managerId) : null,
                    user.CreatedAt);
            })
        ];
    }

    public async Task<Page<ActivityLogResponse>> ListActivityLogsAsync(PageRequest page, CancellationToken cancellationToken)
    {
        var activity = await staff.ListActivityAsync(page, cancellationToken);
        var usernames = await users.GetUsernamesAsync(
            [.. activity.Items.Select(entry => entry.ActorUserId).Distinct()], cancellationToken);

        return new Page<ActivityLogResponse>(
            [
                .. activity.Items.Select(entry => new ActivityLogResponse(
                    entry.Id,
                    entry.Action,
                    entry.ActorUserId,
                    usernames.GetValueOrDefault(entry.ActorUserId, "unknown"),
                    entry.Message,
                    entry.CreatedAt,
                    entry.LeaveRequestId))
            ],
            activity.NextCursor);
    }
}
