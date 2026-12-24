using LeaveManagement.API.Admin.Contracts;
using LeaveManagement.API.Api;

namespace LeaveManagement.API.Admin;

public sealed class AdminService(IAdminRepository repository)
{
    public Task<IReadOnlyList<AdminUserResponse>> ListUsersAsync(CancellationToken cancellationToken)
    {
        return repository.ListUsersAsync(cancellationToken);
    }

    public async Task<Page<ActivityLogResponse>> ListActivityLogsAsync(PageRequest page, CancellationToken cancellationToken)
    {
        var logs = await repository.ListActivityLogsAsync(page, cancellationToken);
        return Page<ActivityLogResponse>.From(logs, page.Limit, log => new PageCursor(log.CreatedAt, log.Id));
    }
}
