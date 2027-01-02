using LeaveManagement.Notifications.Domain;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Notifications;

internal interface IDeadLetterRepository
{
    /// <summary>Replaces the error when it is there already.</summary>
    Task SaveAsync(DeadLetter letter, CancellationToken cancellationToken);

    /// <summary>One entry more than the limit when there is a next page.</summary>
    Task<IReadOnlyList<DeadLetter>> ListAsync(PageRequest page, CancellationToken cancellationToken);

    Task<DeadLetter?> FindAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken);
}
