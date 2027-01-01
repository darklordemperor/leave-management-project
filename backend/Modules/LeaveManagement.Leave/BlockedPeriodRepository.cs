using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Leave;

internal interface IBlockedPeriodRepository
{
    /// <summary>Those that are not over on this day, by date.</summary>
    Task<IReadOnlyList<BlockedPeriod>> ListFromAsync(DateOnly day, CancellationToken cancellationToken);

    /// <summary>Those for a department that share a day with the time between both dates, by date.</summary>
    Task<IReadOnlyList<BlockedPeriod>> ListBetweenAsync(
        DateOnly from,
        DateOnly to,
        string department,
        CancellationToken cancellationToken);

    Task<BlockedPeriod?> FindAsync(Guid id, CancellationToken cancellationToken);

    Task<string?> FindDepartmentOfAsync(Guid userId, CancellationToken cancellationToken);

    void Add(BlockedPeriod period);

    void Remove(BlockedPeriod period);

    void AddActivityLog(ActivityLog activityLog);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

internal sealed class BlockedPeriodRepository(AppDbContext dbContext) : IBlockedPeriodRepository
{
    public async Task<IReadOnlyList<BlockedPeriod>> ListFromAsync(DateOnly day, CancellationToken cancellationToken)
    {
        return await dbContext.BlockedPeriods.AsNoTracking()
            .Where(period => period.EndDate >= day)
            .OrderBy(period => period.StartDate)
            .ThenBy(period => period.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<BlockedPeriod>> ListBetweenAsync(
        DateOnly from,
        DateOnly to,
        string department,
        CancellationToken cancellationToken)
    {
        return await dbContext.BlockedPeriods.AsNoTracking()
            .Where(period => period.EndDate >= from
                             && period.StartDate <= to
                             && (period.Department == null || period.Department == department))
            .OrderBy(period => period.StartDate)
            .ThenBy(period => period.Id)
            .ToListAsync(cancellationToken);
    }

    public Task<BlockedPeriod?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        return dbContext.BlockedPeriods.SingleOrDefaultAsync(period => period.Id == id, cancellationToken);
    }

    public Task<string?> FindDepartmentOfAsync(Guid userId, CancellationToken cancellationToken)
    {
        return dbContext.EmployeeProfiles
            .Where(profile => profile.UserId == userId)
            .Select(profile => profile.Department)
            .SingleOrDefaultAsync(cancellationToken);
    }

    public void Add(BlockedPeriod period) => dbContext.BlockedPeriods.Add(period);

    public void Remove(BlockedPeriod period) => dbContext.BlockedPeriods.Remove(period);

    public void AddActivityLog(ActivityLog activityLog) => dbContext.ActivityLogs.Add(activityLog);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => dbContext.SaveChangesAsync(cancellationToken);
}
