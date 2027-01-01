using LeaveManagement.Notifications.Domain;
using LeaveManagement.Shared.Api;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Notifications;

internal sealed class NotificationRepository(AppDbContext dbContext) : INotificationRepository
{
    public async Task<IReadOnlyList<Notification>> ListByUserAsync(
        Guid userId,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var query = dbContext.Notifications.AsNoTracking().Where(notification => notification.UserId == userId);

        if (page.After is { } after)
        {
            // After an unread one come the older unread ones and all read ones
            query = after.IsRead
                ? query.Where(notification => notification.IsRead && EF.Functions.LessThan(
                    ValueTuple.Create(notification.CreatedAt, notification.Id),
                    ValueTuple.Create(after.CreatedAt, after.Id)))
                : query.Where(notification => notification.IsRead || EF.Functions.LessThan(
                    ValueTuple.Create(notification.CreatedAt, notification.Id),
                    ValueTuple.Create(after.CreatedAt, after.Id)));
        }

        return await query
            .OrderBy(notification => notification.IsRead)
            .ThenByDescending(notification => notification.CreatedAt)
            .ThenByDescending(notification => notification.Id)
            .Take(page.Limit + 1)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> AddOnceAsync(Notification notification, CancellationToken cancellationToken)
    {
        return await dbContext.Database.ExecuteSqlAsync($"""
            INSERT INTO notifications."Notifications" ("Id", "UserId", "Message", "Type", "IsRead", "CreatedAt", "LeaveRequestId")
            VALUES ({notification.Id}, {notification.UserId}, {notification.Message}, {(int)notification.Type},
                    {notification.IsRead}, {notification.CreatedAt}, {notification.LeaveRequestId})
            ON CONFLICT ("Id") DO NOTHING
            """, cancellationToken) > 0;
    }

    public Task<int> CountUnreadAsync(Guid userId, CancellationToken cancellationToken)
    {
        return Unread(userId).CountAsync(cancellationToken);
    }

    public async Task<bool> MarkReadAsync(Guid notificationId, Guid userId, CancellationToken cancellationToken)
    {
        return await dbContext.Notifications
            .Where(notification => notification.Id == notificationId && notification.UserId == userId)
            .ExecuteUpdateAsync(set => set.SetProperty(notification => notification.IsRead, true), cancellationToken) > 0;
    }

    public Task MarkAllReadAsync(Guid userId, CancellationToken cancellationToken)
    {
        return Unread(userId)
            .ExecuteUpdateAsync(set => set.SetProperty(notification => notification.IsRead, true), cancellationToken);
    }

    public Task<NotificationPreference?> GetPreferenceAsync(Guid userId, CancellationToken cancellationToken)
    {
        return dbContext.NotificationPreferences
            .AsNoTracking()
            .SingleOrDefaultAsync(pref => pref.UserId == userId, cancellationToken);
    }

    public async Task SavePreferenceAsync(NotificationPreference preference, CancellationToken cancellationToken)
    {
        var existing = await dbContext.NotificationPreferences
            .SingleOrDefaultAsync(pref => pref.UserId == preference.UserId, cancellationToken);

        if (existing is null)
        {
            dbContext.NotificationPreferences.Add(preference);
        }
        else
        {
            existing.EmailEnabled = preference.EmailEnabled;
            existing.EmailAddress = preference.EmailAddress;
            existing.Language = preference.Language;
            existing.UpdatedAt = preference.UpdatedAt;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private IQueryable<Notification> Unread(Guid userId)
    {
        return dbContext.Notifications.Where(notification => notification.UserId == userId && !notification.IsRead);
    }
}
