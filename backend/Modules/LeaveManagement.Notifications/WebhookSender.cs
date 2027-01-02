using LeaveManagement.Notifications.Domain;
using OpenTelemetry;

namespace LeaveManagement.Notifications;

/// <summary>
/// Sends the messages for webhooks, and tries again later when one does not arrive. A message can arrive twice, when this
/// stops between sending it and saving that; it then has the same id.
/// </summary>
internal sealed class WebhookSender(
    IServiceScopeFactory scopeFactory,
    NotificationMetrics metrics,
    ILogger<WebhookSender> logger) : BackgroundService
{
    private const int BatchSize = 20;
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);

    /// <summary>Longer than a message can take.</summary>
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(2);

    /// <summary>After the first failure, after the second, and so on. Then it is given up.</summary>
    internal static readonly TimeSpan[] RetryDelays =
    [
        TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(10), TimeSpan.FromHours(1), TimeSpan.FromHours(6), TimeSpan.FromHours(24)
    ];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(PollInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                while (await SendDueAsync(DateTime.UtcNow, stoppingToken) == BatchSize)
                {
                    // There may be more
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Failed to send the messages for webhooks; trying again.");
            }
        }
    }

    /// <summary>Returns how many messages it tried.</summary>
    public async Task<int> SendDueAsync(DateTime now, CancellationToken cancellationToken)
    {
        // Looking every few seconds would fill the traces with nothing
        using var quiet = SuppressInstrumentationScope.Begin();
        await using var scope = scopeFactory.CreateAsyncScope();
        var due = await scope.ServiceProvider.GetRequiredService<IWebhookRepository>()
            .TakeDueAsync(now, now + Lease, BatchSize, cancellationToken);
        // At the same time, so that one slow system does not hold up the others
        await Task.WhenAll(due.Select(delivery => SendAsync(delivery, now, cancellationToken)));
        return due.Count;
    }

    private async Task SendAsync(WebhookDelivery delivery, DateTime now, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IWebhookRepository>();
        if (await repository.FindAsync(delivery.WebhookId, cancellationToken) is not { } webhook)
        {
            return;
        }

        var error = await scope.ServiceProvider.GetRequiredService<WebhookClient>()
            .SendAsync(webhook, delivery.Id, delivery.Type, delivery.Body, cancellationToken);
        if (error is null)
        {
            await repository.DeliveredAsync(delivery.Id, now, cancellationToken);
            return;
        }

        DateTime? next = delivery.Attempts <= RetryDelays.Length ? now + RetryDelays[delivery.Attempts - 1] : null;
        await repository.FailedAsync(delivery.Id, error, next, cancellationToken);
        if (next is null)
        {
            metrics.WebhookFailed();
            logger.LogError("Gave up message {Delivery} for webhook {Id}: {Error}", delivery.Id, webhook.Id, error);
        }
    }
}
