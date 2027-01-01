using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Leave;

internal enum LeaveRequestScope
{
    /// <summary>What the role may see: the own requests, those of the team, or all.</summary>
    Default,
    /// <summary>Only the own ones, also for a manager.</summary>
    Own,
    /// <summary>Only those HR decides about, because there is no manager or the manager approved them already.</summary>
    WithoutManager
}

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

    /// <summary>The profiles of the manager and of everybody with this manager.</summary>
    Task<IReadOnlyList<EmployeeProfile>> LockTeamProfilesAsync(Guid managerId, CancellationToken cancellationToken);

    Task<IReadOnlyList<LeaveRequest>> LockPendingAsync(Guid employeeId, CancellationToken cancellationToken);

    /// <summary>Pending and approved requests that share a day with the period, of everybody.</summary>
    Task<IReadOnlyList<LeaveRequest>> LockActiveBetweenAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>Pending and approved requests of an employee that end after this day.</summary>
    Task<IReadOnlyList<LeaveRequest>> LockActiveAfterAsync(Guid employeeId, DateOnly day, CancellationToken cancellationToken);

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
        string? leaveType,
        DateOnly? dateFrom,
        DateOnly? dateTo,
        bool cancellationRequested,
        LeaveRequestScope scope,
        PageRequest page,
        CancellationToken cancellationToken);

    void AddLeaveRequest(LeaveRequest leaveRequest);

    void AddActivityLog(ActivityLog activityLog);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

internal static class LeaveRequestAccess
{
    /// <summary>Who may see the requests of an employee: the employee, the manager or a delegate, and HR.</summary>
    public static async Task<bool> CanViewAsync(
        this ILeaveRequestRepository repository,
        Guid employeeId,
        Guid requesterId,
        UserRole role,
        CancellationToken cancellationToken)
    {
        return employeeId == requesterId || role switch
        {
            UserRole.HRAdmin => true,
            UserRole.Manager => await repository.IsManagerOfEmployeeAsync(requesterId, employeeId, cancellationToken),
            _ => false
        };
    }
}
