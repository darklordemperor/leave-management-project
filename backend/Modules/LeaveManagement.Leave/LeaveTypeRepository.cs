using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Leave;

internal sealed class LeaveTypeRepository(AppDbContext dbContext, ILeavePolicyRepository policies) : ILeaveTypeRepository
{
    public async Task<IReadOnlyList<LeaveTypeDefinition>> ListAsync(CancellationToken cancellationToken)
    {
        var policy = await policies.GetAsync(cancellationToken);
        var added = await dbContext.LeaveTypes.AsNoTracking()
            .OrderBy(type => type.CreatedAt)
            .ThenBy(type => type.Name)
            .ToListAsync(cancellationToken);
        return [.. LeaveTypeDefinition.BuiltIn(policy), .. added];
    }

    public async Task<LeaveTypeDefinition?> FindAsync(string? name, CancellationToken cancellationToken)
    {
        return (await ListAsync(cancellationToken))
            .FirstOrDefault(type => string.Equals(type.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    public Task<LeaveTypeDefinition?> FindForUpdateAsync(string name, CancellationToken cancellationToken)
    {
        return dbContext.LeaveTypes.SingleOrDefaultAsync(type => type.Name == name, cancellationToken);
    }

    public async Task<IReadOnlyList<EmployeeProfile>> LockAllProfilesAsync(CancellationToken cancellationToken)
    {
        return await dbContext.EmployeeProfiles
            .FromSql($"""SELECT * FROM leave."EmployeeProfiles" ORDER BY "UserId" FOR UPDATE""")
            .ToListAsync(cancellationToken);
    }

    public void Add(LeaveTypeDefinition leaveType)
    {
        dbContext.LeaveTypes.Add(leaveType);
    }

    public void AddActivityLog(ActivityLog activityLog)
    {
        dbContext.ActivityLogs.Add(activityLog);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        return dbContext.SaveChangesAsync(cancellationToken);
    }
}
