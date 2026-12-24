using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Api;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Leave;

internal sealed class StaffRepository(AppDbContext dbContext) : IStaffDirectory, INewUserHandler
{
    public void Handle(NewUser user)
    {
        switch (user.Role)
        {
            case UserRole.Manager:
                dbContext.ManagerProfiles.Add(new ManagerProfile
                {
                    Id = Guid.NewGuid(),
                    UserId = user.Id,
                    FirstName = user.FirstName,
                    LastName = user.LastName,
                    Department = user.Department
                });
                break;
            case UserRole.Employee:
                dbContext.EmployeeProfiles.Add(new EmployeeProfile
                {
                    Id = Guid.NewGuid(),
                    UserId = user.Id,
                    FirstName = user.FirstName,
                    LastName = user.LastName,
                    Department = user.Department,
                    ManagerId = user.ManagerId,
                    AnnualLeaveBalance = 10,
                    SickLeaveBalance = 5,
                    JoinedAt = user.RegisteredAt
                });
                break;
        }
    }

    public async Task<IReadOnlyList<StaffMember>> ListStaffAsync(CancellationToken cancellationToken)
    {
        var employees = await dbContext.EmployeeProfiles
            .Select(p => new StaffMember(p.UserId, p.FirstName, p.LastName, p.Department, p.ManagerId))
            .ToListAsync(cancellationToken);
        var managers = await dbContext.ManagerProfiles
            .Select(p => new StaffMember(p.UserId, p.FirstName, p.LastName, p.Department, null))
            .ToListAsync(cancellationToken);
        return [.. employees, .. managers];
    }

    public async Task<Page<LeaveActivity>> ListActivityAsync(PageRequest page, CancellationToken cancellationToken)
    {
        var query = dbContext.ActivityLogs.AsQueryable();

        if (page.After is { } after)
        {
            query = query.Where(log => EF.Functions.LessThan(
                ValueTuple.Create(log.CreatedAt, log.Id),
                ValueTuple.Create(after.CreatedAt, after.Id)));
        }

        var logs = await query
            .OrderByDescending(log => log.CreatedAt)
            .ThenByDescending(log => log.Id)
            .Take(page.Limit + 1)
            .Select(log => new LeaveActivity(
                log.Id, log.Action.ToString(), log.ActorUserId, log.Message, log.CreatedAt, log.LeaveRequestId))
            .ToListAsync(cancellationToken);
        return Page<LeaveActivity>.From(logs, page.Limit, log => new PageCursor(log.CreatedAt, log.Id));
    }
}
