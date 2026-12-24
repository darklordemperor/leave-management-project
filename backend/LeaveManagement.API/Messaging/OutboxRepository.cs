using System.Diagnostics;
using LeaveManagement.API.Data;
using LeaveManagement.API.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.API.Messaging;

public sealed class OutboxRepository(LeaveManagementDbContext dbContext) : IOutboxRepository
{
    private const long PublisherLock = 7_201_001;

    public void Add(LeaveEvent leaveEvent)
    {
        dbContext.OutboxEvents.Add(new OutboxEvent
        {
            EventId = leaveEvent.Id,
            Type = leaveEvent.Type.ToString(),
            Key = leaveEvent.EmployeeId.ToString(),
            Payload = leaveEvent.ToJson(),
            TraceParent = Activity.Current?.Id,
            CreatedAt = leaveEvent.OccurredAt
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
