using LeaveManagement.API.Admin.Contracts;
using LeaveManagement.API.Domain.Entities;

namespace LeaveManagement.API.Admin;

public sealed class AdminService(IAdminRepository repository)
{
    public async Task<IReadOnlyList<AdminUserResponse>> ListUsersAsync(CancellationToken cancellationToken)
    {
        var users = await repository.ListUsersAsync(cancellationToken);
        return users.Select(ToUserResponse).ToList();
    }

    public async Task<IReadOnlyList<ActivityLogResponse>> ListActivityLogsAsync(CancellationToken cancellationToken)
    {
        var logs = await repository.ListActivityLogsAsync(cancellationToken);
        return logs.Select(ToActivityResponse).ToList();
    }

    private static AdminUserResponse ToUserResponse(User user)
    {
        var employeeProfile = user.EmployeeProfile;
        var managerProfile = user.ManagerProfile;

        return new AdminUserResponse(
            user.Id,
            user.Username,
            user.Role.ToString(),
            employeeProfile?.FirstName ?? managerProfile?.FirstName,
            employeeProfile?.LastName ?? managerProfile?.LastName,
            employeeProfile?.Department ?? managerProfile?.Department,
            employeeProfile?.Manager?.Username,
            user.CreatedAt);
    }

    private static ActivityLogResponse ToActivityResponse(ActivityLog log)
    {
        return new ActivityLogResponse(
            log.Id,
            log.Action.ToString(),
            log.ActorUserId,
            log.Actor?.Username ?? "unknown",
            log.Message,
            log.CreatedAt,
            log.LeaveRequestId);
    }
}
