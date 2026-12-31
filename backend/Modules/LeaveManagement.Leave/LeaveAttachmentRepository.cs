using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Leave;

internal sealed class LeaveAttachmentRepository(AppDbContext dbContext) : ILeaveAttachmentRepository
{
    public async Task<IReadOnlyList<LeaveAttachmentResponse>> ListAsync(
        Guid leaveRequestId,
        CancellationToken cancellationToken)
    {
        return await dbContext.LeaveAttachments.AsNoTracking()
            .Where(a => a.LeaveRequestId == leaveRequestId)
            .OrderByDescending(a => a.CreatedAt)
            .Select(a => new LeaveAttachmentResponse(a.Id, a.LeaveRequestId, a.FileName, a.ContentType, a.SizeBytes, a.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, int>> CountAsync(
        IReadOnlyCollection<Guid> leaveRequestIds,
        CancellationToken cancellationToken)
    {
        return await dbContext.LeaveAttachments
            .Where(a => leaveRequestIds.Contains(a.LeaveRequestId))
            .GroupBy(a => a.LeaveRequestId)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Key, group => group.Count, cancellationToken);
    }

    public Task<LeaveAttachment?> FindAsync(Guid leaveRequestId, Guid attachmentId, CancellationToken cancellationToken)
    {
        return dbContext.LeaveAttachments
            .SingleOrDefaultAsync(a => a.Id == attachmentId && a.LeaveRequestId == leaveRequestId, cancellationToken);
    }

    public void Add(LeaveAttachment attachment)
    {
        dbContext.LeaveAttachments.Add(attachment);
    }

    public void Remove(LeaveAttachment attachment)
    {
        dbContext.LeaveAttachments.Remove(attachment);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        return dbContext.SaveChangesAsync(cancellationToken);
    }
}
