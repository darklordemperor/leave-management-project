using LeaveManagement.Leave.Domain;

namespace LeaveManagement.Leave;

internal interface ILeaveDraftRepository
{
    /// <summary>The one that changed last comes first.</summary>
    Task<IReadOnlyList<LeaveDraft>> ListAsync(Guid employeeId, CancellationToken cancellationToken);

    /// <summary>To change it. Null when it is not a draft of this employee.</summary>
    Task<LeaveDraft?> FindAsync(Guid employeeId, Guid id, CancellationToken cancellationToken);

    void Add(LeaveDraft draft);

    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>Returns false when it is not a draft of this employee.</summary>
    Task<bool> DeleteAsync(Guid employeeId, Guid id, CancellationToken cancellationToken);
}
