using LeaveManagement.Leave.Domain;

namespace LeaveManagement.Leave;

/// <param name="UserId">Whose last working day is over.</param>
/// <param name="SetByUserId">The HR admin who set it.</param>
/// <param name="ReplacementManagerId">Who takes over the team.</param>
internal sealed record DueDeparture(Guid UserId, Guid SetByUserId, Guid? ReplacementManagerId);

/// <summary>Finds the work of <see cref="LeaveMaintenanceService"/>.</summary>
internal interface IMaintenanceRepository
{
    Task<IReadOnlyList<DueDeparture>> ListDeparturesAsync(DateOnly today, CancellationToken cancellationToken);

    /// <summary>Who still has days of the year before in this balance year, and was not told that they expire.</summary>
    Task<IReadOnlyList<Guid>> ListToRemindAsync(int balanceYear, int limit, CancellationToken cancellationToken);

    /// <summary>Who still has days of the year before in one of these balance years.</summary>
    Task<IReadOnlyList<Guid>> ListWithCarriedOverDaysAsync(int fromYear, int toYear, int limit, CancellationToken cancellationToken);

    /// <summary>Who still has time off for overtime that could be taken until before this day.</summary>
    Task<IReadOnlyList<Guid>> ListWithExpiredOvertimeAsync(DateOnly today, int limit, CancellationToken cancellationToken);

    /// <summary>Files of leave that ended before this day, without requests that still wait for a decision.</summary>
    Task<IReadOnlyList<LeaveAttachment>> ListAttachmentsBeforeAsync(DateOnly day, int limit, CancellationToken cancellationToken);

    Task DeleteAttachmentAsync(Guid id, CancellationToken cancellationToken);
}
