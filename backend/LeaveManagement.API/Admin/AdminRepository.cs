using LeaveManagement.API.Admin.Contracts;
using LeaveManagement.API.Api;
using LeaveManagement.API.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.API.Admin;

/// <summary>Reads only the columns of the responses, so no password hash leaves the database.</summary>
public sealed class AdminRepository(LeaveManagementDbContext dbContext) : IAdminRepository
{
    public async Task<IReadOnlyList<AdminUserResponse>> ListUsersAsync(CancellationToken cancellationToken)
    {
        return await dbContext.Users
            .OrderByDescending(user => user.CreatedAt)
            .Select(user => new AdminUserResponse(
                user.Id,
                user.Username,
                user.Role.ToString(),
                user.EmployeeProfile!.FirstName ?? user.ManagerProfile!.FirstName,
                user.EmployeeProfile!.LastName ?? user.ManagerProfile!.LastName,
                user.EmployeeProfile!.Department ?? user.ManagerProfile!.Department,
                user.EmployeeProfile!.Manager!.Username,
                user.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ActivityLogResponse>> ListActivityLogsAsync(
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var query = dbContext.ActivityLogs.AsQueryable();

        if (page.After is { } after)
        {
            query = query.Where(log => EF.Functions.LessThan(
                ValueTuple.Create(log.CreatedAt, log.Id),
                ValueTuple.Create(after.CreatedAt, after.Id)));
        }

        return await query
            .OrderByDescending(log => log.CreatedAt)
            .ThenByDescending(log => log.Id)
            .Take(page.Limit + 1)
            .Select(log => new ActivityLogResponse(
                log.Id,
                log.Action.ToString(),
                log.ActorUserId,
                log.Actor!.Username,
                log.Message,
                log.CreatedAt,
                log.LeaveRequestId))
            .ToListAsync(cancellationToken);
    }
}
