using LeaveManagement.Leave.Domain;

namespace LeaveManagement.Leave;

internal interface IDelegationRepository
{
    Task<IReadOnlyList<ManagerDelegation>> ListByManagerAsync(Guid managerId, CancellationToken cancellationToken);

    void Add(ManagerDelegation delegation);

    Task<bool> DeleteAsync(Guid managerId, Guid delegationId, CancellationToken cancellationToken);

    /// <summary>Deletes the delegations from and to a manager that end on this day or later.</summary>
    Task DeleteFromDayAsync(Guid managerId, DateOnly day, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
