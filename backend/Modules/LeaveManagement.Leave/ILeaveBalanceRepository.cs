using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Leave;

internal interface ILeaveBalanceRepository
{
    /// <summary>Newest first, and one entry more than the limit when there is a next page. Null without a profile.</summary>
    Task<IReadOnlyList<LeaveBalanceChange>?> ListChangesAsync(
        Guid userId, PageRequest page, CancellationToken cancellationToken);
}
