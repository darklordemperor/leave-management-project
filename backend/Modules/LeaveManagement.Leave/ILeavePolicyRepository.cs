using LeaveManagement.Leave.Domain;

namespace LeaveManagement.Leave;

internal interface ILeavePolicyRepository
{
    /// <summary>The defaults when nobody has saved a policy.</summary>
    Task<LeavePolicy> GetAsync(CancellationToken cancellationToken);

    /// <summary>The policy to change, which is new when there is none.</summary>
    Task<LeavePolicy> GetForUpdateAsync(CancellationToken cancellationToken);

    void AddActivityLog(ActivityLog activityLog);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
