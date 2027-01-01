using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Leave;

internal sealed class DelegationRepository(AppDbContext dbContext) : IDelegationRepository
{
    public async Task<IReadOnlyList<ManagerDelegation>> ListByManagerAsync(
        Guid managerId,
        CancellationToken cancellationToken)
    {
        return await dbContext.ManagerDelegations.AsNoTracking()
            .Where(d => d.ManagerId == managerId)
            .OrderByDescending(d => d.StartDate)
            .ToListAsync(cancellationToken);
    }

    public void Add(ManagerDelegation delegation)
    {
        dbContext.ManagerDelegations.Add(delegation);
    }

    public async Task<bool> DeleteAsync(Guid managerId, Guid delegationId, CancellationToken cancellationToken)
    {
        return await dbContext.ManagerDelegations
            .Where(d => d.Id == delegationId && d.ManagerId == managerId)
            .ExecuteDeleteAsync(cancellationToken) == 1;
    }

    public Task DeleteFromDayAsync(Guid managerId, DateOnly day, CancellationToken cancellationToken)
    {
        return dbContext.ManagerDelegations
            .Where(d => (d.ManagerId == managerId || d.DelegateManagerId == managerId) && d.EndDate >= day)
            .ExecuteDeleteAsync(cancellationToken);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        return dbContext.SaveChangesAsync(cancellationToken);
    }
}
