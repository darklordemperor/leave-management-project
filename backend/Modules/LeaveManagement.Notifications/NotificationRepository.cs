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

    public Task<int> DeleteBeforeAsync(DateTime createdBefore, CancellationToken cancellationToken)
    {
        // Reads the whole table, but only once a day, so it is not worth an index that every new notification pays for
        return dbContext.Notifications
            .Where(notification => notification.CreatedAt < createdBefore)
            .ExecuteDeleteAsync(cancellationToken);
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
            preference.LastSummaryOn = DateOnly.FromDateTime(preference.UpdatedAt);
            dbContext.NotificationPreferences.Add(preference);
        }
        else
        {
            if (existing.EmailAddress != preference.EmailAddress)
            {
                // When the last code was sent stays, so nobody can send one to many addresses at once
                existing.EmailConfirmedAt = null;
                existing.EmailCodeHash = null;
            }

            existing.EmailEnabled = preference.EmailEnabled;
            existing.EmailAddress = preference.EmailAddress;
            existing.Language = preference.Language;
            if (existing.SummaryEmail != preference.SummaryEmail)
            {
                existing.SummaryEmail = preference.SummaryEmail;
                existing.LastSummaryOn = DateOnly.FromDateTime(preference.UpdatedAt);
            }

            existing.UpdatedAt = preference.UpdatedAt;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> ListDueSummariesAsync(
        DateOnly dailyBefore,
        DateOnly weeklyBefore,
        CancellationToken cancellationToken)
    {
        return await DueSummaries(dailyBefore, weeklyBefore).Select(pref => pref.UserId).ToListAsync(cancellationToken);
    }

    public async Task<NotificationPreference?> TakeSummaryAsync(
        Guid userId,
        DateOnly today,
        DateOnly weeklyBefore,
        CancellationToken cancellationToken)
    {
        return await DueSummaries(today, weeklyBefore)
            .Where(pref => pref.UserId == userId)
            .ExecuteUpdateAsync(set => set.SetProperty(pref => pref.LastSummaryOn, today), cancellationToken) == 1
            ? await GetPreferenceAsync(userId, cancellationToken)
            : null;
    }

    private IQueryable<NotificationPreference> DueSummaries(DateOnly dailyBefore, DateOnly weeklyBefore)
    {
        return dbContext.NotificationPreferences.Where(pref =>
            pref.EmailConfirmedAt != null
            && ((pref.SummaryEmail == SummaryEmail.Daily && pref.LastSummaryOn < dailyBefore)
                || (pref.SummaryEmail == SummaryEmail.Weekly && pref.LastSummaryOn < weeklyBefore)));
    }

    public async Task<bool> TrySaveEmailCodeAsync(
        Guid userId,
        string emailAddress,
        string codeHash,
        DateTime now,
        DateTime notAfter,
        CancellationToken cancellationToken)
    {
        return await dbContext.NotificationPreferences
            .Where(pref => pref.UserId == userId
                && pref.EmailAddress == emailAddress
                && pref.EmailConfirmedAt == null
                && (pref.EmailCodeSentAt == null || pref.EmailCodeSentAt <= notAfter))
            .ExecuteUpdateAsync(set => set
                .SetProperty(pref => pref.EmailCodeHash, codeHash)
                .SetProperty(pref => pref.EmailCodeSentAt, now)
                .SetProperty(pref => pref.EmailCodeAttempts, 0), cancellationToken) == 1;
    }

    public async Task<bool> TryConfirmEmailAsync(
        Guid userId,
        string codeHash,
        DateTime now,
        DateTime sentAfter,
        int maxAttempts,
        CancellationToken cancellationToken)
    {
        var counted = await dbContext.NotificationPreferences
            .Where(pref => pref.UserId == userId
                && pref.EmailCodeHash != null
                && pref.EmailCodeSentAt > sentAfter
                && pref.EmailCodeAttempts < maxAttempts)
            .ExecuteUpdateAsync(
                set => set.SetProperty(pref => pref.EmailCodeAttempts, pref => pref.EmailCodeAttempts + 1), cancellationToken);

        return counted == 1 && await dbContext.NotificationPreferences
            .Where(pref => pref.UserId == userId && pref.EmailCodeHash == codeHash)
            .ExecuteUpdateAsync(set => set
                .SetProperty(pref => pref.EmailConfirmedAt, now)
                .SetProperty(pref => pref.EmailCodeHash, (string?)null), cancellationToken) == 1;
    }

    private IQueryable<Notification> Unread(Guid userId)
    {
        return dbContext.Notifications.Where(notification => notification.UserId == userId && !notification.IsRead);
    }
}
