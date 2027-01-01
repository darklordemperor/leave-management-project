using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Api;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Leave;

internal sealed class LeaveBalanceRepository(AppDbContext dbContext) : ILeaveBalanceRepository
{
    public async Task<IReadOnlyList<LeaveBalanceChange>?> ListChangesAsync(
        Guid userId,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var profileId = await dbContext.EmployeeProfiles
            .Where(profile => profile.UserId == userId)
            .Select(profile => (Guid?)profile.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (profileId is null)
        {
            return null;
        }

        var changes = dbContext.LeaveBalanceChanges.AsNoTracking().Where(change => change.EmployeeProfileId == profileId);
        if (page.After is { } after)
        {
            changes = changes.Where(change => EF.Functions.LessThan(
                ValueTuple.Create(change.CreatedAt, change.Id),
                ValueTuple.Create(after.CreatedAt, after.Id)));
        }

        return await changes
            .OrderByDescending(change => change.CreatedAt)
            .ThenByDescending(change => change.Id)
            .Take(page.Limit + 1)
            .ToListAsync(cancellationToken);
    }
}
