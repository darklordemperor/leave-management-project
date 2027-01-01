using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Data;
using LeaveManagement.Shared.Messaging;

namespace LeaveManagement.Leave;

/// <summary>
/// Periodically reminds managers, or HR when there is no manager, about pending leave requests that have waited over 48 hours or are expiring within 3 days.
/// </summary>
internal sealed class LeaveRequestReminderService(
    IServiceScopeFactory scopeFactory,
    ILogger<LeaveRequestReminderService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);
    private static readonly TimeSpan PendingThreshold = TimeSpan.FromHours(48);
    private static readonly TimeSpan ExpiringSoonWindow = TimeSpan.FromDays(3);
    private const int BatchSize = 200;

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
            var reminders = scope.ServiceProvider.GetRequiredService<IReminderRepository>();
            var requests = scope.ServiceProvider.GetRequiredService<ILeaveRequestRepository>();
            var outbox = scope.ServiceProvider.GetRequiredService<IOutbox>();
            var transactions = scope.ServiceProvider.GetRequiredService<ITransactionRunner>();
            var thaiTypes = (await scope.ServiceProvider.GetRequiredService<ILeaveTypeRepository>().ListAsync(cancellationToken))
                .ToDictionary(type => type.Name, type => type.ThaiName);
            var hrAdmins = await scope.ServiceProvider.GetRequiredService<IUserDirectory>()
                .ListActiveUserIdsAsync(UserRole.HRAdmin, cancellationToken);
            var now = DateTime.UtcNow;

            var sent = 0;
            while (true)
            {
                var due = await reminders.ListDueAsync(
                    now, now - PendingThreshold, now + ExpiringSoonWindow, BatchSize, cancellationToken);
                if (due.Count == 0)
                {
                    break;
                }

                foreach (var reminder in due)
                {
                    if (await transactions.RunAsync(
                        token => RemindAsync(reminders, requests, outbox, thaiTypes, hrAdmins, reminder, now, token), cancellationToken))
                    {
                        sent++;
                    }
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

    /// <summary>
    /// The lock makes another instance with the same request wait, and then see that the reminder exists. A request that was
    /// decided meanwhile needs none.
    /// </summary>
    private static async Task<bool> RemindAsync(
        IReminderRepository reminders,
        ILeaveRequestRepository requests,
        IOutbox outbox,
        IReadOnlyDictionary<string, string> thaiTypes,
        IReadOnlyList<Guid> hrAdmins,
        DueReminder due,
        DateTime now,
        CancellationToken cancellationToken)
    {
        if (await requests.LockLeaveRequestAsync(due.LeaveRequestId, cancellationToken)
                is not { Status: LeaveRequestStatus.Pending } request
            || await reminders.ExistsAsync(due.LeaveRequestId, due.ReminderType, cancellationToken))
        {
            return false;
        }

        reminders.Add(new LeaveReminder
        {
            Id = Guid.NewGuid(),
            LeaveRequestId = request.Id,
            ReminderType = due.ReminderType,
            SentAt = now
        });
        foreach (var recipient in due.ManagerId is { } managerId ? [managerId] : hrAdmins)
        {
            outbox.Add(LeaveEvent.From(
                request, LeaveEventType.Reminder, now, recipient, thaiTypes.GetValueOrDefault(request.LeaveType)));
        }

        await reminders.SaveChangesAsync(cancellationToken);
        return true;
    }
}
