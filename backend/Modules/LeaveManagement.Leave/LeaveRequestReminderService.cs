using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Data;
using LeaveManagement.Shared.Messaging;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Leave;

/// <summary>
/// Periodically reminds managers about pending leave requests that have waited over 48 hours or are expiring within 3 days.
/// </summary>
internal sealed class LeaveRequestReminderService(
    IServiceScopeFactory scopeFactory,
    ILogger<LeaveRequestReminderService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);
    private static readonly TimeSpan PendingThreshold = TimeSpan.FromHours(48);
    private static readonly TimeSpan ExpiringSoonWindow = TimeSpan.FromDays(3);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await SendRemindersAsync(stoppingToken);
        }
    }

    public async Task<int> SendRemindersAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var outbox = scope.ServiceProvider.GetRequiredService<IOutbox>();
            var transactions = scope.ServiceProvider.GetRequiredService<ITransactionRunner>();
            var now = DateTime.UtcNow;

            var cutoffCreated = now - PendingThreshold;
            var cutoffExpiring = now + ExpiringSoonWindow;

            var candidates = await (
                from request in db.LeaveRequests.AsNoTracking()
                join profile in db.EmployeeProfiles.AsNoTracking() on request.EmployeeId equals profile.UserId
                where request.Status == LeaveRequestStatus.Pending
                      && profile.ManagerId != null
                      && request.ExpiresAt > now
                      && (request.CreatedAt <= cutoffCreated || request.ExpiresAt <= cutoffExpiring)
                select new { Request = request, ManagerId = profile.ManagerId!.Value })
                .Take(200)
                .ToListAsync(cancellationToken);

            var sent = 0;
            foreach (var item in candidates)
            {
                var reminderType = item.Request.ExpiresAt <= cutoffExpiring ? "ExpiringSoon" : "Pending48h";
                var created = await transactions.RunAsync(async token =>
                {
                    if (await db.LeaveReminders.AnyAsync(
                        r => r.LeaveRequestId == item.Request.Id && r.ReminderType == reminderType, token))
                    {
                        return false;
                    }

                    db.LeaveReminders.Add(new LeaveReminder
                    {
                        Id = Guid.NewGuid(),
                        LeaveRequestId = item.Request.Id,
                        ReminderType = reminderType,
                        SentAt = now
                    });
                    outbox.Add(LeaveEvent.From(item.Request, LeaveEventType.Reminder, now, item.ManagerId));
                    await db.SaveChangesAsync(token);
                    return true;
                }, cancellationToken);

                if (created)
                {
                    sent++;
                }
            }

            if (sent > 0)
            {
                logger.LogInformation("Queued {Count} manager SLA reminders.", sent);
            }

            return sent;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to process manager SLA reminders.");
            return 0;
        }
    }
}
