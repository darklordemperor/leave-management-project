using LeaveManagement.API.Data;
using LeaveManagement.API.Domain.Entities;
using LeaveManagement.API.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace LeaveManagement.API.LeaveRequests;

public sealed class LeaveRequestRepository(LeaveManagementDbContext dbContext) : ILeaveRequestRepository
{
    public Task<bool> ExistsByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken)
    {
        return dbContext.LeaveRequests.AnyAsync(request => request.IdempotencyKey == idempotencyKey, cancellationToken);
    }

    public Task<bool> HasOverlapAsync(Guid employeeId, DateOnly startDate, DateOnly endDate, CancellationToken cancellationToken)
    {
        return dbContext.LeaveRequests.AnyAsync(existing =>
            existing.EmployeeId == employeeId
            && existing.Status != LeaveRequestStatus.Cancelled
            && existing.Status != LeaveRequestStatus.Expired
            && existing.StartDate <= endDate
            && existing.EndDate >= startDate,
            cancellationToken);
    }

    public Task<EmployeeProfile?> FindEmployeeProfileAsync(Guid userId, CancellationToken cancellationToken)
    {
        return dbContext.EmployeeProfiles.SingleOrDefaultAsync(profile => profile.UserId == userId, cancellationToken);
    }

    public Task<LeaveRequest?> FindLeaveRequestAsync(Guid id, CancellationToken cancellationToken)
    {
        return dbContext.LeaveRequests.SingleOrDefaultAsync(request => request.Id == id, cancellationToken);
    }

    public Task<bool> IsManagerOfEmployeeAsync(Guid managerId, Guid employeeId, CancellationToken cancellationToken)
    {
        return dbContext.EmployeeProfiles.AnyAsync(
            profile => profile.UserId == employeeId && profile.ManagerId == managerId,
            cancellationToken);
    }

    public async Task<IReadOnlyList<LeaveRequest>> ListScopedAsync(
        Guid requesterId,
        UserRole role,
        LeaveRequestStatus? status,
        LeaveType? leaveType,
        DateOnly? dateFrom,
        DateOnly? dateTo,
        CancellationToken cancellationToken)
    {
        var query = dbContext.LeaveRequests.AsQueryable();

        query = role switch
        {
            UserRole.Employee => query.Where(request => request.EmployeeId == requesterId),
            UserRole.Manager => query.Where(request => dbContext.EmployeeProfiles
                .Any(profile => profile.UserId == request.EmployeeId && profile.ManagerId == requesterId)),
            UserRole.HRAdmin => query,
            _ => query.Where(_ => false)
        };

        if (status is not null)
        {
            query = query.Where(request => request.Status == status);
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

        return await query.OrderByDescending(request => request.CreatedAt).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<LeaveRequest>> ListExpiredPendingAsync(DateTime now, CancellationToken cancellationToken)
    {
        return await dbContext.LeaveRequests
            .Where(request => request.Status == LeaveRequestStatus.Pending && request.ExpiresAt <= now)
            .ToListAsync(cancellationToken);
    }

    public async Task<IDictionary<Guid, EmployeeProfile>> GetEmployeeProfilesByUserIdsAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken)
    {
        return await dbContext.EmployeeProfiles
            .Where(profile => userIds.Contains(profile.UserId))
            .ToDictionaryAsync(profile => profile.UserId, cancellationToken);
    }

    public void AddLeaveRequest(LeaveRequest leaveRequest)
    {
        dbContext.LeaveRequests.Add(leaveRequest);
    }

    public void AddNotification(Notification notification)
    {
        dbContext.Notifications.Add(notification);
    }

    public void AddActivityLog(ActivityLog activityLog)
    {
        dbContext.ActivityLogs.Add(activityLog);
    }

    public Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken)
    {
        return dbContext.Database.BeginTransactionAsync(cancellationToken);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        return dbContext.SaveChangesAsync(cancellationToken);
    }

    public void ClearChanges()
    {
        dbContext.ChangeTracker.Clear();
    }
}
