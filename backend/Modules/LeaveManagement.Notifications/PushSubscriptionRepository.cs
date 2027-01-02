using LeaveManagement.Notifications.Domain;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Notifications;

internal sealed class PushSubscriptionRepository(AppDbContext dbContext) : IPushSubscriptionRepository
{
    public async Task<IReadOnlyList<PushSubscription>> ListAsync(Guid userId, CancellationToken cancellationToken)
    {
        return await dbContext.PushSubscriptions.AsNoTracking()
            .Where(subscription => subscription.UserId == userId)
            .ToListAsync(cancellationToken);
    }

    public Task<PushSubscription?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        return dbContext.PushSubscriptions.AsNoTracking()
            .SingleOrDefaultAsync(subscription => subscription.Id == id, cancellationToken);
    }

    public async Task SaveAsync(PushSubscription subscription, CancellationToken cancellationToken)
    {
        await dbContext.Database.ExecuteSqlAsync($"""
            INSERT INTO notifications."PushSubscriptions"
                ("Id", "UserId", "Endpoint", "P256dh", "Auth", "Language", "CreatedAt")
            VALUES ({subscription.Id}, {subscription.UserId}, {subscription.Endpoint}, {subscription.P256dh},
                    {subscription.Auth}, {subscription.Language}, {subscription.CreatedAt})
            ON CONFLICT ("Endpoint") DO UPDATE
            SET "UserId" = EXCLUDED."UserId", "P256dh" = EXCLUDED."P256dh", "Auth" = EXCLUDED."Auth",
                "Language" = EXCLUDED."Language", "CreatedAt" = EXCLUDED."CreatedAt"
            """, cancellationToken);

        var newest = dbContext.PushSubscriptions
            .Where(other => other.UserId == subscription.UserId)
            .OrderByDescending(other => other.CreatedAt)
            .ThenByDescending(other => other.Id)
            .Take(PushSubscription.MaxPerUser)
            .Select(other => other.Id);
        await dbContext.PushSubscriptions
            .Where(other => other.UserId == subscription.UserId && !newest.Contains(other.Id))
            .ExecuteDeleteAsync(cancellationToken);
    }

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        return dbContext.PushSubscriptions.Where(subscription => subscription.Id == id)
            .ExecuteDeleteAsync(cancellationToken);
    }

    public Task DeleteAsync(Guid userId, string endpoint, CancellationToken cancellationToken)
    {
        return dbContext.PushSubscriptions
            .Where(subscription => subscription.UserId == userId && subscription.Endpoint == endpoint)
            .ExecuteDeleteAsync(cancellationToken);
    }
}
