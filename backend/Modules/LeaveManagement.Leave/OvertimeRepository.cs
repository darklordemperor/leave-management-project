using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Api;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Leave;

internal interface IOvertimeRepository
{
    /// <summary>Lock the employee profile first.</summary>
    Task<OvertimeRequest?> LockAsync(Guid id, CancellationToken cancellationToken);

    Task<Guid?> FindEmployeeIdAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Whether the employee has a request for this day that waits or was approved.</summary>
    Task<bool> ExistsAsync(Guid employeeId, DateOnly workedOn, CancellationToken cancellationToken);

    Task<IReadOnlyList<OvertimeRequest>> LockPendingAsync(Guid employeeId, CancellationToken cancellationToken);

    /// <summary>One entry more than the limit when there is a next page, newest first.</summary>
    Task<IReadOnlyList<OvertimeRequest>> ListOwnAsync(Guid employeeId, PageRequest page, CancellationToken cancellationToken);

    /// <summary>Those that wait for this manager, or for HR without one.</summary>
    Task<IReadOnlyList<OvertimeRequest>> ListToDecideAsync(
        Guid? managerId,
        PageRequest page,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<CompensatoryDay>> ListDaysAsync(Guid employeeId, CancellationToken cancellationToken);

    void Add(OvertimeRequest request);
}

internal sealed class OvertimeRepository(AppDbContext dbContext) : IOvertimeRepository
{
    public async Task<OvertimeRequest?> LockAsync(Guid id, CancellationToken cancellationToken)
    {
        return (await dbContext.OvertimeRequests
            .FromSql($"""SELECT * FROM leave."OvertimeRequests" WHERE "Id" = {id} FOR UPDATE""")
            .ToListAsync(cancellationToken)).SingleOrDefault();
    }

    public Task<Guid?> FindEmployeeIdAsync(Guid id, CancellationToken cancellationToken)
    {
        return dbContext.OvertimeRequests
            .Where(request => request.Id == id)
            .Select(request => (Guid?)request.EmployeeId)
            .SingleOrDefaultAsync(cancellationToken);
    }

    public Task<bool> ExistsAsync(Guid employeeId, DateOnly workedOn, CancellationToken cancellationToken)
    {
        return dbContext.OvertimeRequests.AnyAsync(
            request => request.EmployeeId == employeeId
                       && request.WorkedOn == workedOn
                       && (request.Status == OvertimeStatus.Pending || request.Status == OvertimeStatus.Approved),
            cancellationToken);
    }

    public async Task<IReadOnlyList<OvertimeRequest>> LockPendingAsync(Guid employeeId, CancellationToken cancellationToken)
    {
        return await dbContext.OvertimeRequests
            .FromSql($"""
                SELECT * FROM leave."OvertimeRequests"
                WHERE "EmployeeId" = {employeeId} AND "Status" = {(int)OvertimeStatus.Pending}
                ORDER BY "Id"
                FOR UPDATE
                """)
            .ToListAsync(cancellationToken);
    }

    public Task<IReadOnlyList<OvertimeRequest>> ListOwnAsync(
        Guid employeeId,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        return ListAsync(dbContext.OvertimeRequests.Where(request => request.EmployeeId == employeeId), page, cancellationToken);
    }

    public Task<IReadOnlyList<OvertimeRequest>> ListToDecideAsync(
        Guid? managerId,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var delegations = dbContext.ManagerDelegations;
        var people = managerId is null
            ? dbContext.EmployeeProfiles.Where(profile => profile.ManagerId == null)
            : dbContext.EmployeeProfiles.Where(profile =>
                profile.ManagerId == managerId
                || (profile.ManagerId != null
                    && delegations.Any(d =>
                        d.ManagerId == profile.ManagerId
                        && d.DelegateManagerId == managerId
                        && d.StartDate <= today
                        && d.EndDate >= today)));
        return ListAsync(
            dbContext.OvertimeRequests.Where(request =>
                request.Status == OvertimeStatus.Pending && people.Any(profile => profile.UserId == request.EmployeeId)),
            page,
            cancellationToken);
    }

    public async Task<IReadOnlyList<CompensatoryDay>> ListDaysAsync(Guid employeeId, CancellationToken cancellationToken)
    {
        return await dbContext.EmployeeProfiles.AsNoTracking()
            .Where(profile => profile.UserId == employeeId)
            .Select(profile => profile.CompensatoryDays)
            .SingleOrDefaultAsync(cancellationToken) ?? [];
    }

    public void Add(OvertimeRequest request) => dbContext.OvertimeRequests.Add(request);

    private static async Task<IReadOnlyList<OvertimeRequest>> ListAsync(
        IQueryable<OvertimeRequest> requests,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        if (page.After is { } after)
        {
            requests = requests.Where(request => EF.Functions.LessThan(
                ValueTuple.Create(request.CreatedAt, request.Id),
                ValueTuple.Create(after.CreatedAt, after.Id)));
        }

        return await requests
            .AsNoTracking()
            .OrderByDescending(request => request.CreatedAt)
            .ThenByDescending(request => request.Id)
            .Take(page.Limit + 1)
            .ToListAsync(cancellationToken);
    }
}
