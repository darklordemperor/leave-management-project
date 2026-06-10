using LeaveManagement.API.Domain.Entities;
using LeaveManagement.API.Domain.Enums;
using Microsoft.EntityFrameworkCore.Storage;

namespace LeaveManagement.API.LeaveRequests;

public interface ILeaveRequestRepository
{
    Task<bool> ExistsByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken);

    Task<bool> HasOverlapAsync(Guid employeeId, DateOnly startDate, DateOnly endDate, CancellationToken cancellationToken);

    Task<EmployeeProfile?> FindEmployeeProfileAsync(Guid userId, CancellationToken cancellationToken);

    Task<LeaveRequest?> FindLeaveRequestAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> IsManagerOfEmployeeAsync(Guid managerId, Guid employeeId, CancellationToken cancellationToken);

    Task<IReadOnlyList<LeaveRequest>> ListScopedAsync(
        Guid requesterId,
        UserRole role,
        LeaveRequestStatus? status,
        LeaveType? leaveType,
        DateOnly? dateFrom,
        DateOnly? dateTo,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<LeaveRequest>> ListExpiredPendingAsync(DateTime now, CancellationToken cancellationToken);

    Task<IDictionary<Guid, EmployeeProfile>> GetEmployeeProfilesByUserIdsAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken);

    void AddLeaveRequest(LeaveRequest leaveRequest);

    void AddNotification(Notification notification);

    void AddActivityLog(ActivityLog activityLog);

    Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);

    void ClearChanges();
}
