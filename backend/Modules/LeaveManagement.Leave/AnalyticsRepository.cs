using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Leave;

internal sealed class AnalyticsRepository(AppDbContext dbContext) : IAnalyticsRepository
{
    public async Task<IReadOnlyList<AnalyticsRow>> ListByStartYearAsync(
        int year,
        Guid? managerId,
        CancellationToken cancellationToken)
    {
        var yearStart = new DateOnly(year, 1, 1);
        var yearEnd = new DateOnly(year, 12, 31);

        var profiles = dbContext.EmployeeProfiles.AsNoTracking();
        if (managerId is not null)
        {
            profiles = profiles.Where(profile => profile.ManagerId == managerId);
        }

        return await (
            from request in dbContext.LeaveRequests.AsNoTracking()
            join profile in profiles on request.EmployeeId equals profile.UserId
            where request.StartDate >= yearStart && request.StartDate <= yearEnd
            select new AnalyticsRow(
                request.LeaveType,
                request.StartDate,
                request.Days,
                request.Status,
                request.CreatedAt,
                request.UpdatedAt,
                profile.Department)).ToListAsync(cancellationToken);
    }
}
