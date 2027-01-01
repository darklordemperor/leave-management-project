using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Leave;

/// <summary>
/// The Lock methods keep their rows locked until the transaction ends. To rule out deadlocks everyone locks in the same
/// order: first employee profiles by user id, then the manager profile for the places of the team (see
/// <see cref="ITeamRepository"/>), then leave requests by employee id and id.
/// </summary>
internal interface ILeaveRequestRepository
{
    Task<EmployeeProfile?> LockEmployeeProfileAsync(Guid userId, CancellationToken cancellationToken);

    Task<IDictionary<Guid, EmployeeProfile>> LockEmployeeProfilesAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken);

    /// <summary>The profiles of everybody with this manager.</summary>
    Task<IReadOnlyList<EmployeeProfile>> LockTeamProfilesAsync(Guid managerId, CancellationToken cancellationToken);

    Task<IReadOnlyList<LeaveRequest>> LockPendingAsync(Guid employeeId, CancellationToken cancellationToken);

    Task<LeaveRequest?> LockLeaveRequestAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<LeaveRequest>> LockExpiredPendingAsync(
        IReadOnlyCollection<Guid> employeeIds,
        DateTime now,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> ListEmployeesWithExpiredPendingAsync(DateTime now, int limit, CancellationToken cancellationToken);

    /// <summary>Whether another request that is neither cancelled nor expired has the same key.</summary>
    Task<bool> ExistsByIdempotencyKeyAsync(string idempotencyKey, Guid? exceptId, CancellationToken cancellationToken);

    /// <summary>Whether another request that is neither cancelled nor expired shares a day with the period.</summary>
    Task<bool> HasOverlapAsync(
        Guid employeeId,
        DateOnly startDate,
        DateOnly endDate,
        Guid? exceptId,
        CancellationToken cancellationToken);

    Task<LeaveRequest?> FindLeaveRequestAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The owner of a request, which never changes.</summary>
    Task<Guid?> FindEmployeeIdAsync(Guid leaveRequestId, CancellationToken cancellationToken);

    Task<bool> IsManagerOfEmployeeAsync(Guid managerId, Guid employeeId, CancellationToken cancellationToken);

    /// <summary>First and last names by user id.</summary>
    Task<IReadOnlyDictionary<Guid, string>> ListEmployeeNamesAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken);

    /// <summary>One entry more than the limit when there is a next page.</summary>
    Task<IReadOnlyList<LeaveRequest>> ListScopedAsync(
        Guid requesterId,
        UserRole role,
        LeaveRequestStatus? status,
        LeaveType? leaveType,
        DateOnly? dateFrom,
        DateOnly? dateTo,
        bool cancellationRequested,
        PageRequest page,
        CancellationToken cancellationToken);

    void AddLeaveRequest(LeaveRequest leaveRequest);

    void AddActivityLog(ActivityLog activityLog);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
