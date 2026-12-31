using LeaveManagement.Leave.Domain;

namespace LeaveManagement.Leave;

internal interface IDelegationRepository
{
    Task<IReadOnlyList<ManagerDelegation>> ListByManagerAsync(Guid managerId, CancellationToken cancellationToken);

    void Add(ManagerDelegation delegation);

    Task<bool> DeleteAsync(Guid managerId, Guid delegationId, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
