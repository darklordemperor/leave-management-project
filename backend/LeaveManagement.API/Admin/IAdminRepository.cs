using LeaveManagement.API.Admin.Contracts;
using LeaveManagement.API.Api;

namespace LeaveManagement.API.Admin;

public interface IAdminRepository
{
    Task<IReadOnlyList<AdminUserResponse>> ListUsersAsync(CancellationToken cancellationToken);

    /// <summary>One entry more than the limit when there is a next page.</summary>
    Task<IReadOnlyList<ActivityLogResponse>> ListActivityLogsAsync(PageRequest page, CancellationToken cancellationToken);
}
