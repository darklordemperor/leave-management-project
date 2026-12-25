using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Leave;

internal sealed class TeamRepository(AppDbContext dbContext) : ITeamRepository
{
    public Task<EmployeeProfile?> FindEmployeeProfileAsync(Guid userId, CancellationToken cancellationToken)
    {
        return dbContext.EmployeeProfiles.AsNoTracking()
            .SingleOrDefaultAsync(profile => profile.UserId == userId, cancellationToken);
    }

    public Task<ManagerProfile?> FindManagerProfileAsync(Guid userId, CancellationToken cancellationToken)
    {
        return dbContext.ManagerProfiles.AsNoTracking()
            .SingleOrDefaultAsync(profile => profile.UserId == userId, cancellationToken);
    }

    public async Task<ManagerProfile?> LockManagerProfileAsync(Guid userId, CancellationToken cancellationToken)
    {
        var profiles = await dbContext.ManagerProfiles
            .FromSql($"""SELECT * FROM leave."ManagerProfiles" WHERE "UserId" = {userId} FOR UPDATE""")
            .ToListAsync(cancellationToken);
        return profiles.SingleOrDefault();
    }

    public async Task<IReadOnlyList<AwayPeriod>> ListAwayAsync(
        Guid managerId,
        DateOnly from,
        DateOnly to,
        Guid employeeId,
        CancellationToken cancellationToken)
    {
        var team = dbContext.EmployeeProfiles.Where(profile => profile.ManagerId == managerId);
        return await dbContext.LeaveRequests
            .Where(request =>
                (request.Status == LeaveRequestStatus.Pending || request.Status == LeaveRequestStatus.Approved)
                && request.LeaveType != LeaveType.Sick
                && request.EmployeeId != employeeId
                && request.StartDate <= to
                && request.EndDate >= from
                && team.Any(profile => profile.UserId == request.EmployeeId))
            .Select(request => new AwayPeriod(request.StartDate, request.EndDate))
            .ToListAsync(cancellationToken);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        return dbContext.SaveChangesAsync(cancellationToken);
    }
}
