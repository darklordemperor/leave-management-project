using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Leave;

internal interface IIntegrationRepository
{
    /// <summary>
    /// Approved and cancelled leave, in the order in which it changed. One entry more than the limit when there is a next page.
    /// </summary>
    Task<IReadOnlyList<LeaveRequest>> ListAsync(
        DateOnly? from, DateOnly? to, DateTime? changedSince, PageRequest page, CancellationToken cancellationToken);
}
