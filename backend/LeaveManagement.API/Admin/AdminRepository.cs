using LeaveManagement.API.Data;
using LeaveManagement.API.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.API.Admin;

public sealed class AdminRepository(LeaveManagementDbContext dbContext) : IAdminRepository
{
    public async Task<IReadOnlyList<User>> ListUsersAsync(CancellationToken cancellationToken)
    {
        return await dbContext.Users
            .Include(user => user.EmployeeProfile)
                .ThenInclude(profile => profile!.Manager)
            .Include(user => user.ManagerProfile)
            .OrderByDescending(user => user.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ActivityLog>> ListActivityLogsAsync(CancellationToken cancellationToken)
    {
        return await dbContext.ActivityLogs
            .Include(log => log.Actor)
            .OrderByDescending(log => log.CreatedAt)
            .ToListAsync(cancellationToken);
    }
}
