using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;

namespace LeaveManagement.Leave;

internal sealed class DelegationService(IDelegationRepository repository, IUserDirectory users)
{
    public async Task<IReadOnlyList<ManagerDelegationResponse>> ListAsync(
        Guid managerId,
        CancellationToken cancellationToken)
    {
        var delegations = await repository.ListByManagerAsync(managerId, cancellationToken);
        var names = await users.GetUsernamesAsync(
            [.. delegations.Select(d => d.DelegateManagerId).Distinct()], cancellationToken);
        return [.. delegations.Select(d => ToResponse(d, names.GetValueOrDefault(d.DelegateManagerId, "unknown")))];
    }

    public async Task<(ManagerDelegationResponse? Delegation, string? Error)> CreateAsync(
        Guid managerId,
        CreateDelegationRequest request,
        CancellationToken cancellationToken)
    {
        if (request.EndDate < request.StartDate)
        {
            return (null, "End date must be on or after start date.");
        }

        var delegateUser = await users.FindManagerByUsernameAsync(request.DelegateUsername.Trim(), cancellationToken);
        if (delegateUser is null)
        {
            return (null, "Delegate manager username was not found.");
        }

        if (delegateUser.Id == managerId)
        {
            return (null, "You cannot delegate approval authority to yourself.");
        }

        var delegation = new ManagerDelegation
        {
            Id = Guid.NewGuid(),
            ManagerId = managerId,
            DelegateManagerId = delegateUser.Id,
            StartDate = request.StartDate,
            EndDate = request.EndDate,
            CreatedAt = DateTime.UtcNow
        };

        repository.Add(delegation);
        await repository.SaveChangesAsync(cancellationToken);
        return (ToResponse(delegation, delegateUser.Username), null);
    }

    public Task<bool> DeleteAsync(Guid managerId, Guid delegationId, CancellationToken cancellationToken)
    {
        return repository.DeleteAsync(managerId, delegationId, cancellationToken);
    }

    private static ManagerDelegationResponse ToResponse(ManagerDelegation delegation, string delegateUsername)
    {
        return new ManagerDelegationResponse(
            delegation.Id,
            delegation.ManagerId,
            delegation.DelegateManagerId,
            delegateUsername,
            delegation.StartDate,
            delegation.EndDate,
            delegation.CreatedAt);
    }
}
