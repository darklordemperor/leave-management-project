using LeaveManagement.Notifications.Contracts;
using LeaveManagement.Notifications.Domain;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Notifications;

internal sealed class WebhookRepository(AppDbContext dbContext) : IWebhookRepository
{
    public async Task<IReadOnlyList<WebhookResponse>> ListAsync(CancellationToken cancellationToken)
    {
        var deliveries = dbContext.WebhookDeliveries;
        return await dbContext.Webhooks
            .OrderBy(webhook => webhook.Name)
            .ThenBy(webhook => webhook.Id)
            .Select(webhook => new WebhookResponse(
                webhook.Id,
                webhook.Name,
                webhook.Url,
                webhook.CreatedAt,
                deliveries.Where(d => d.WebhookId == webhook.Id).Max(d => d.DeliveredAt),
                deliveries.Count(d => d.WebhookId == webhook.Id && d.DeliveredAt == null && d.NextAttemptAt != null),
                deliveries.Count(d => d.WebhookId == webhook.Id && d.DeliveredAt == null && d.NextAttemptAt == null),
                deliveries.Where(d => d.WebhookId == webhook.Id && d.DeliveredAt == null && d.LastError != null)
                    .OrderByDescending(d => d.CreatedAt)
                    .Select(d => d.LastError)
                    .FirstOrDefault()))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> ListIdsAsync(CancellationToken cancellationToken)
    {
        return await dbContext.Webhooks.Select(webhook => webhook.Id).ToListAsync(cancellationToken);
    }

    public async Task<int> LockAndCountAsync(CancellationToken cancellationToken)
    {
        await dbContext.Database.ExecuteSqlAsync(
            $"""LOCK TABLE notifications."Webhooks" IN SHARE ROW EXCLUSIVE MODE""", cancellationToken);
        return await dbContext.Webhooks.CountAsync(cancellationToken);
    }

    public Task<Webhook?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        return dbContext.Webhooks.SingleOrDefaultAsync(webhook => webhook.Id == id, cancellationToken);
    }

    public void Add(Webhook webhook) => dbContext.Webhooks.Add(webhook);

    public void Remove(Webhook webhook) => dbContext.Webhooks.Remove(webhook);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => dbContext.SaveChangesAsync(cancellationToken);

    public Task AddDeliveryOnceAsync(WebhookDelivery delivery, CancellationToken cancellationToken)
    {
        return dbContext.Database.ExecuteSqlAsync($"""
            INSERT INTO notifications."WebhookDeliveries"
                ("Id", "WebhookId", "EventId", "Type", "Body", "Attempts", "NextAttemptAt", "CreatedAt")
            SELECT {delivery.Id}, webhook."Id", {delivery.EventId}, {delivery.Type}, {delivery.Body}, 0,
                   {delivery.NextAttemptAt}, {delivery.CreatedAt}
            FROM notifications."Webhooks" AS webhook
            WHERE webhook."Id" = {delivery.WebhookId}
            ON CONFLICT ("WebhookId", "EventId") DO NOTHING
            """, cancellationToken);
    }

    public async Task<IReadOnlyList<WebhookDelivery>> TakeDueAsync(
        DateTime now,
        DateTime leaseUntil,
        int limit,
        CancellationToken cancellationToken)
    {
        return await dbContext.WebhookDeliveries
            .FromSql($"""
                UPDATE notifications."WebhookDeliveries"
                SET "Attempts" = "Attempts" + 1, "NextAttemptAt" = {leaseUntil}
                WHERE "Id" IN (
                    SELECT "Id" FROM notifications."WebhookDeliveries"
                    WHERE "NextAttemptAt" <= {now}
                    ORDER BY "NextAttemptAt"
                    LIMIT {limit}
                    FOR UPDATE SKIP LOCKED)
                RETURNING *
                """)
            .AsNoTracking()
            .ToListAsync(cancellationToken);
    }

    public Task DeliveredAsync(Guid deliveryId, DateTime now, CancellationToken cancellationToken)
    {
        return dbContext.WebhookDeliveries.Where(delivery => delivery.Id == deliveryId)
            .ExecuteUpdateAsync(set => set
                .SetProperty(delivery => delivery.DeliveredAt, now)
                .SetProperty(delivery => delivery.NextAttemptAt, (DateTime?)null)
                .SetProperty(delivery => delivery.LastError, (string?)null), cancellationToken);
    }

    public Task FailedAsync(Guid deliveryId, string error, DateTime? nextAttemptAt, CancellationToken cancellationToken)
    {
        return dbContext.WebhookDeliveries.Where(delivery => delivery.Id == deliveryId)
            .ExecuteUpdateAsync(set => set
                .SetProperty(delivery => delivery.NextAttemptAt, nextAttemptAt)
                .SetProperty(delivery => delivery.LastError, error), cancellationToken);
    }

    public Task<int> RetryFailedAsync(Guid webhookId, DateTime now, CancellationToken cancellationToken)
    {
        return dbContext.WebhookDeliveries
            .Where(delivery => delivery.WebhookId == webhookId
                               && delivery.NextAttemptAt == null
                               && delivery.DeliveredAt == null)
            .ExecuteUpdateAsync(set => set
                .SetProperty(delivery => delivery.Attempts, 0)
                .SetProperty(delivery => delivery.NextAttemptAt, now), cancellationToken);
    }

    public Task<int> DeleteFinishedBeforeAsync(DateTime createdBefore, CancellationToken cancellationToken)
    {
        return dbContext.WebhookDeliveries
            .Where(delivery => delivery.NextAttemptAt == null && delivery.CreatedAt < createdBefore)
            .ExecuteDeleteAsync(cancellationToken);
    }
}
