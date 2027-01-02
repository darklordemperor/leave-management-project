using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Leave;

internal sealed class LeaveDraftRepository(AppDbContext dbContext) : ILeaveDraftRepository
{
    public async Task<IReadOnlyList<LeaveDraft>> ListAsync(Guid employeeId, CancellationToken cancellationToken)
    {
        return await dbContext.LeaveDrafts.AsNoTracking()
            .Where(draft => draft.EmployeeId == employeeId)
            .OrderByDescending(draft => draft.UpdatedAt)
            .ToListAsync(cancellationToken);
    }

    public Task<LeaveDraft?> FindAsync(Guid employeeId, Guid id, CancellationToken cancellationToken)
    {
        return dbContext.LeaveDrafts.SingleOrDefaultAsync(
            draft => draft.Id == id && draft.EmployeeId == employeeId, cancellationToken);
    }

    public void Add(LeaveDraft draft)
    {
        dbContext.LeaveDrafts.Add(draft);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        return dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> DeleteAsync(Guid employeeId, Guid id, CancellationToken cancellationToken)
    {
        return await dbContext.LeaveDrafts
            .Where(draft => draft.Id == id && draft.EmployeeId == employeeId)
            .ExecuteDeleteAsync(cancellationToken) == 1;
    }
}
