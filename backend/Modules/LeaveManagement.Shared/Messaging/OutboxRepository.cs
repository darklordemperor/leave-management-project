using System.Diagnostics;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Shared.Messaging;

internal sealed class OutboxRepository(AppDbContext dbContext) : IOutboxRepository
{
    private const long PublisherLock = 7_201_001;

    public void Add(OutboxMessage message)
    {
        dbContext.OutboxEvents.Add(new OutboxEvent
        {
            EventId = message.Id,
            Topic = message.Topic,
            Type = message.Type,
            Key = message.Key,
            Payload = message.Payload,
            TraceParent = Activity.Current?.Id,
            CreatedAt = message.CreatedAt
        });
    }

    public async Task<OutboxBacklog> GetBacklogAsync(CancellationToken cancellationToken)
    {
        return await Unpublished()
            .GroupBy(_ => 1)
            .Select(events => new OutboxBacklog(events.Count(), events.Min(e => e.CreatedAt)))
            .SingleOrDefaultAsync(cancellationToken) ?? new OutboxBacklog(0, null);
    }

    public async Task<bool> TryLockForPublishingAsync(CancellationToken cancellationToken)
    {
        // An instance that hangs loses its connection and with it the lock. Longer than Kafka may take to answer
        await dbContext.Database.ExecuteSqlAsync(
            $"SET LOCAL idle_in_transaction_session_timeout = '60s'", cancellationToken);
        return (await dbContext.Database
            .SqlQuery<bool>($"""SELECT pg_try_advisory_xact_lock({PublisherLock}) AS "Value" """)
            .ToListAsync(cancellationToken)).Single();
    }

    public async Task<IReadOnlyList<OutboxEvent>> ListUnpublishedAsync(int limit, CancellationToken cancellationToken)
    {
        return await Unpublished()
            .OrderBy(e => e.Sequence)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    public Task MarkPublishedAsync(IReadOnlyCollection<long> sequences, DateTime now, CancellationToken cancellationToken)
    {
        return dbContext.OutboxEvents
            .Where(e => sequences.Contains(e.Sequence))
            .ExecuteUpdateAsync(set => set.SetProperty(e => e.PublishedAt, now), cancellationToken);
    }

    public Task<int> DeletePublishedBeforeAsync(DateTime before, CancellationToken cancellationToken)
    {
        return dbContext.OutboxEvents.Where(e => e.PublishedAt < before).ExecuteDeleteAsync(cancellationToken);
    }

    private IQueryable<OutboxEvent> Unpublished()
    {
        return dbContext.OutboxEvents.AsNoTracking().Where(e => e.PublishedAt == null);
    }
}
