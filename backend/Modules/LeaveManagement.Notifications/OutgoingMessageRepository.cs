using LeaveManagement.Notifications.Domain;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Notifications;

internal sealed class OutgoingMessageRepository(AppDbContext dbContext) : IOutgoingMessageRepository
{
    public void Add(OutgoingMessage message)
    {
        dbContext.OutgoingMessages.Add(message);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        return dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<OutgoingMessage>> TakeDueAsync(
        DateTime now,
        DateTime leaseUntil,
        int limit,
        CancellationToken cancellationToken)
    {
        return await dbContext.OutgoingMessages
            .FromSql($"""
                UPDATE notifications."OutgoingMessages"
                SET "Attempts" = "Attempts" + 1, "NextAttemptAt" = {leaseUntil}
                WHERE "Id" IN (
                    SELECT "Id" FROM notifications."OutgoingMessages"
                    WHERE "NextAttemptAt" <= {now}
                    ORDER BY "NextAttemptAt"
                    LIMIT {limit}
                    FOR UPDATE SKIP LOCKED)
                RETURNING *
                """)
            .AsNoTracking()
            .ToListAsync(cancellationToken);
    }

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        return dbContext.OutgoingMessages.Where(message => message.Id == id).ExecuteDeleteAsync(cancellationToken);
    }

    public Task RetryAtAsync(Guid id, DateTime nextAttemptAt, CancellationToken cancellationToken)
    {
        return dbContext.OutgoingMessages.Where(message => message.Id == id)
            .ExecuteUpdateAsync(
                set => set.SetProperty(message => message.NextAttemptAt, nextAttemptAt), cancellationToken);
    }

    public Task<DateTime?> FindOldestDelayedEmailAsync(CancellationToken cancellationToken)
    {
        return dbContext.OutgoingMessages
            .Where(message => message.Channel == OutgoingChannel.Email && message.Attempts > 0)
            .MinAsync(message => (DateTime?)message.CreatedAt, cancellationToken);
    }
}
