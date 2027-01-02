using LeaveManagement.Notifications.Domain;
using LeaveManagement.Shared.Api;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Notifications;

internal sealed class DeadLetterRepository(AppDbContext dbContext) : IDeadLetterRepository
{
    public Task SaveAsync(DeadLetter letter, CancellationToken cancellationToken)
    {
        return dbContext.Database.ExecuteSqlAsync($"""
            INSERT INTO notifications."DeadLetters" ("Id", "Payload", "Error", "FailedAt")
            VALUES ({letter.Id}, {letter.Payload}, {letter.Error}, {letter.FailedAt})
            ON CONFLICT ("Id") DO UPDATE SET "Error" = excluded."Error", "FailedAt" = excluded."FailedAt"
            """, cancellationToken);
    }

    public async Task<IReadOnlyList<DeadLetter>> ListAsync(PageRequest page, CancellationToken cancellationToken)
    {
        var query = dbContext.DeadLetters.AsNoTracking();
        if (page.After is { } after)
        {
            query = query.Where(letter => EF.Functions.LessThan(
                ValueTuple.Create(letter.FailedAt, letter.Id), ValueTuple.Create(after.CreatedAt, after.Id)));
        }

        return await query
            .OrderByDescending(letter => letter.FailedAt)
            .ThenByDescending(letter => letter.Id)
            .Take(page.Limit + 1)
            .ToListAsync(cancellationToken);
    }

    public Task<DeadLetter?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        return dbContext.DeadLetters.AsNoTracking().SingleOrDefaultAsync(letter => letter.Id == id, cancellationToken);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        return await dbContext.DeadLetters.Where(letter => letter.Id == id).ExecuteDeleteAsync(cancellationToken) > 0;
    }
}
