using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;

namespace LeaveManagement.Leave;

internal interface ILeaveAttachmentRepository
{
    Task<IReadOnlyList<LeaveAttachmentResponse>> ListAsync(Guid leaveRequestId, CancellationToken cancellationToken);

    /// <summary>How many files each request has. Requests without one are missing.</summary>
    Task<IReadOnlyDictionary<Guid, int>> CountAsync(
        IReadOnlyCollection<Guid> leaveRequestIds,
        CancellationToken cancellationToken);

    Task<LeaveAttachment?> FindAsync(Guid leaveRequestId, Guid attachmentId, CancellationToken cancellationToken);

    void Add(LeaveAttachment attachment);

    void Remove(LeaveAttachment attachment);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
