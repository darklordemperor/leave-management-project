using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Leave;

internal sealed class LeavePolicyRepository(AppDbContext dbContext) : ILeavePolicyRepository
{
    public async Task<LeavePolicy> GetAsync(CancellationToken cancellationToken)
    {
        return await dbContext.LeavePolicies.AsNoTracking()
            .SingleOrDefaultAsync(p => p.Id == LeavePolicy.SingletonId, cancellationToken)
            ?? new LeavePolicy { Id = LeavePolicy.SingletonId, UpdatedAt = DateTime.UtcNow };
    }

    public async Task<LeavePolicy> GetForUpdateAsync(CancellationToken cancellationToken)
    {
        var policy = await dbContext.LeavePolicies
            .SingleOrDefaultAsync(p => p.Id == LeavePolicy.SingletonId, cancellationToken);
        if (policy is null)
        {
            policy = new LeavePolicy { Id = LeavePolicy.SingletonId };
            dbContext.LeavePolicies.Add(policy);
        }

        return policy;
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
