using LeaveManagement.Leave.Contracts;

namespace LeaveManagement.Notifications;

/// <summary>Once a day deletes notifications that are older than HR wants to keep them. Off until HR sets a period.</summary>
internal sealed class NotificationCleanupService(
    IServiceScopeFactory scopeFactory,
    ILogger<NotificationCleanupService> logger) : BackgroundService
{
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
