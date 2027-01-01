using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Api;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Leave;

internal sealed class LeaveRequestRepository(AppDbContext dbContext) : ILeaveRequestRepository
{
    public async Task<EmployeeProfile?> LockEmployeeProfileAsync(Guid userId, CancellationToken cancellationToken)
    {
        var profiles = await LockEmployeeProfilesAsync([userId], cancellationToken);
        return profiles.TryGetValue(userId, out var profile) ? profile : null;
    }

    public async Task<IDictionary<Guid, EmployeeProfile>> LockEmployeeProfilesAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken)
    {
        var ids = userIds.ToArray();
        return await dbContext.EmployeeProfiles
            .FromSql($"""SELECT * FROM leave."EmployeeProfiles" WHERE "UserId" = ANY({ids}) ORDER BY "UserId" FOR UPDATE""")
            .ToDictionaryAsync(profile => profile.UserId, cancellationToken);
    }

    public async Task<IReadOnlyList<EmployeeProfile>> LockTeamProfilesAsync(
        Guid managerId,
        CancellationToken cancellationToken)
    {
        return await dbContext.EmployeeProfiles
            .FromSql($"""SELECT * FROM leave."EmployeeProfiles" WHERE "ManagerId" = {managerId} OR "UserId" = {managerId} ORDER BY "UserId" FOR UPDATE""")
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<LeaveRequest>> LockPendingAsync(Guid employeeId, CancellationToken cancellationToken)
    {
        return await dbContext.LeaveRequests
            .FromSql($"""
                SELECT *, xmin FROM leave."LeaveRequests"
                WHERE "EmployeeId" = {employeeId} AND "Status" = {(int)LeaveRequestStatus.Pending}
                ORDER BY "Id"
                FOR UPDATE
                """)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<LeaveRequest>> LockActiveBetweenAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken)
    {
        return await dbContext.LeaveRequests
            .FromSql($"""
                SELECT *, xmin FROM leave."LeaveRequests"
                WHERE "Status" IN ({(int)LeaveRequestStatus.Pending}, {(int)LeaveRequestStatus.Approved})
                  AND "StartDate" <= {to} AND "EndDate" >= {from}
                ORDER BY "EmployeeId", "Id"
                FOR UPDATE
                """)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<LeaveRequest>> LockActiveAfterAsync(
        Guid employeeId,
        DateOnly day,
        CancellationToken cancellationToken)
    {
        return await dbContext.LeaveRequests
            .FromSql($"""
                SELECT *, xmin FROM leave."LeaveRequests"
                WHERE "EmployeeId" = {employeeId}
                  AND "Status" IN ({(int)LeaveRequestStatus.Pending}, {(int)LeaveRequestStatus.Approved})
                  AND "EndDate" > {day}
                ORDER BY "Id"
                FOR UPDATE
                """)
            .ToListAsync(cancellationToken);
    }

    public async Task<LeaveRequest?> LockLeaveRequestAsync(Guid id, CancellationToken cancellationToken)
    {
        var requests = await dbContext.LeaveRequests
            .FromSql($"""SELECT *, xmin FROM leave."LeaveRequests" WHERE "Id" = {id} FOR UPDATE""")
            .ToListAsync(cancellationToken);
        return requests.SingleOrDefault();
    }

    public async Task<IReadOnlyList<LeaveRequest>> LockExpiredPendingAsync(
        IReadOnlyCollection<Guid> employeeIds,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var ids = employeeIds.ToArray();
        return await dbContext.LeaveRequests
            .FromSql($"""
                SELECT *, xmin FROM leave."LeaveRequests"
                WHERE "EmployeeId" = ANY({ids}) AND "Status" = {(int)LeaveRequestStatus.Pending} AND "ExpiresAt" <= {now}
                ORDER BY "EmployeeId", "Id"
                FOR UPDATE
                """)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> ListEmployeesWithExpiredPendingAsync(
        DateTime now,
        int limit,
        CancellationToken cancellationToken)
    {
        return await dbContext.LeaveRequests
            .Where(request => request.Status == LeaveRequestStatus.Pending && request.ExpiresAt <= now)
            .Select(request => request.EmployeeId)
            .Distinct()
            .OrderBy(employeeId => employeeId)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    public Task<bool> ExistsByIdempotencyKeyAsync(string idempotencyKey, Guid? exceptId, CancellationToken cancellationToken)
    {
        return ActiveExcept(exceptId).AnyAsync(request => request.IdempotencyKey == idempotencyKey, cancellationToken);
    }

    public Task<bool> HasOverlapAsync(
        Guid employeeId,
        DateOnly startDate,
        DateOnly endDate,
        Guid? exceptId,
        CancellationToken cancellationToken)
    {
        return ActiveExcept(exceptId).AnyAsync(existing =>
            existing.EmployeeId == employeeId
            && existing.StartDate <= endDate
            && existing.EndDate >= startDate,
            cancellationToken);
    }

    public Task<LeaveRequest?> FindLeaveRequestAsync(Guid id, CancellationToken cancellationToken)
    {
        return dbContext.LeaveRequests.SingleOrDefaultAsync(request => request.Id == id, cancellationToken);
    }

    public Task<Guid?> FindEmployeeIdAsync(Guid leaveRequestId, CancellationToken cancellationToken)
    {
        return dbContext.LeaveRequests
            .Where(request => request.Id == leaveRequestId)
            .Select(request => (Guid?)request.EmployeeId)
            .SingleOrDefaultAsync(cancellationToken);
    }

    public Task<bool> IsManagerOfEmployeeAsync(Guid managerId, Guid employeeId, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var delegations = dbContext.ManagerDelegations;
        return dbContext.EmployeeProfiles.AnyAsync(
            profile => profile.UserId == employeeId
                       && (profile.ManagerId == managerId
                           || (profile.ManagerId != null
                               && delegations.Any(d =>
                                   d.ManagerId == profile.ManagerId
                                   && d.DelegateManagerId == managerId
                                   && d.StartDate <= today
                                   && d.EndDate >= today))),
            cancellationToken);
    }

    public Task<bool> HasNoManagerAsync(Guid employeeId, CancellationToken cancellationToken)
    {
        return dbContext.EmployeeProfiles.AnyAsync(
            profile => profile.UserId == employeeId && profile.ManagerId == null, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, string>> ListEmployeeNamesAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken)
    {
        return await dbContext.EmployeeProfiles
            .AsNoTracking()
            .Where(profile => userIds.Contains(profile.UserId))
            .ToDictionaryAsync(profile => profile.UserId, profile => profile.FullName, cancellationToken);
    }

    public async Task<IReadOnlyList<LeaveRequest>> ListScopedAsync(
        Guid requesterId,
        UserRole role,
        LeaveRequestStatus? status,
        string? leaveType,
        DateOnly? dateFrom,
        DateOnly? dateTo,
        bool cancellationRequested,
        LeaveRequestScope scope,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var query = dbContext.LeaveRequests.AsNoTracking();
        var profiles = dbContext.EmployeeProfiles;
        var delegations = dbContext.ManagerDelegations;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        query = role switch
        {
            _ when scope == LeaveRequestScope.Own => query.Where(request => request.EmployeeId == requesterId),
            UserRole.Employee => query.Where(request => request.EmployeeId == requesterId),
            UserRole.Manager => query.Where(request => profiles.Any(profile =>
                profile.UserId == request.EmployeeId
                && (profile.ManagerId == requesterId
                    || (profile.ManagerId != null
                        && delegations.Any(d =>
                            d.ManagerId == profile.ManagerId
                            && d.DelegateManagerId == requesterId
                            && d.StartDate <= today
                            && d.EndDate >= today))))),
            UserRole.HRAdmin when scope == LeaveRequestScope.WithoutManager => query.Where(request => profiles.Any(profile =>
                profile.UserId == request.EmployeeId && profile.ManagerId == null)),
            UserRole.HRAdmin => query,
            _ => query.Where(_ => false)
        };

        if (status is not null)
        {
            query = query.Where(request => request.Status == status);
        }

        if (cancellationRequested)
        {
            // The same condition as the filter of the index
            query = query.Where(request =>
                request.Status == LeaveRequestStatus.Approved && request.CancellationRequestedAt != null);
        }

        if (leaveType is not null)
        {
            query = query.Where(request => request.LeaveType == leaveType);
        }

        if (dateFrom is not null)
        {
            query = query.Where(request => request.EndDate >= dateFrom);
        }

        if (dateTo is not null)
        {
            query = query.Where(request => request.StartDate <= dateTo);
        }

        if (page.After is { } after)
        {
            query = query.Where(request => EF.Functions.LessThan(
                ValueTuple.Create(request.CreatedAt, request.Id),
                ValueTuple.Create(after.CreatedAt, after.Id)));
        }

        return await query
            .OrderByDescending(request => request.CreatedAt)
            .ThenByDescending(request => request.Id)
            .Take(page.Limit + 1)
            .ToListAsync(cancellationToken);
    }

    public void AddLeaveRequest(LeaveRequest leaveRequest)
    {
        dbContext.LeaveRequests.Add(leaveRequest);
    }

    public void AddActivityLog(ActivityLog activityLog)
    {
        dbContext.ActivityLogs.Add(activityLog);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        return dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>The same condition as the filter of the unique index on the idempotency key.</summary>
    private IQueryable<LeaveRequest> ActiveExcept(Guid? exceptId)
    {
        return dbContext.LeaveRequests.Where(request =>
            request.Id != exceptId
            && request.Status != LeaveRequestStatus.Cancelled
            && request.Status != LeaveRequestStatus.Expired);
    }
}
