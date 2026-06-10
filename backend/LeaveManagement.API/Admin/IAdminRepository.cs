using LeaveManagement.API.Domain.Entities;

namespace LeaveManagement.API.Admin;

public interface IAdminRepository
{
    Task<IReadOnlyList<User>> ListUsersAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<ActivityLog>> ListActivityLogsAsync(CancellationToken cancellationToken);
}
