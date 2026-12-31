using LeaveManagement.Leave.Domain;

namespace LeaveManagement.Leave;

internal sealed record DueReminder(Guid LeaveRequestId, Guid ManagerId, string ReminderType);

internal interface IReminderRepository
{
    /// <summary>
    /// Pending requests that wait since <paramref name="createdBefore"/> or expire before <paramref name="expiresBefore"/>,
    /// oldest first, without those whose manager got this reminder already.
    /// </summary>
    Task<IReadOnlyList<DueReminder>> ListDueAsync(
        DateTime now,
        DateTime createdBefore,
        DateTime expiresBefore,
        int limit,
        CancellationToken cancellationToken);

    Task<bool> ExistsAsync(Guid leaveRequestId, string reminderType, CancellationToken cancellationToken);

    void Add(LeaveReminder reminder);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
