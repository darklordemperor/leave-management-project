using LeaveManagement.Leave.Contracts;

namespace LeaveManagement.Notifications;

/// <summary>
/// Once a day deletes notifications that are older than HR wants to keep them, which is off until HR sets a period, and
/// messages for webhooks that are done.
/// </summary>
internal sealed class NotificationCleanupService(
    IServiceScopeFactory scopeFactory,
    ILogger<NotificationCleanupService> logger) : BackgroundService
{
    private const int KeepWebhookDays = 30;
    private static readonly TimeSpan Interval = TimeSpan.FromDays(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);

        do
        {
            await CleanUpAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task CleanUpAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IWebhookRepository>()
                .DeleteFinishedBeforeAsync(DateTime.UtcNow.AddDays(-KeepWebhookDays), cancellationToken);

            var months = await scope.ServiceProvider.GetRequiredService<IRetentionPolicy>()
                .GetNotificationMonthsAsync(cancellationToken);
            if (months == 0)
            {
                return;
            }

            var deleted = await scope.ServiceProvider.GetRequiredService<INotificationRepository>()
                .DeleteBeforeAsync(DateTime.UtcNow.AddMonths(-months), cancellationToken);
            logger.LogInformation("Deleted {Count} notifications older than {Months} months.", deleted, months);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to delete old notifications.");
        }
    }
}
