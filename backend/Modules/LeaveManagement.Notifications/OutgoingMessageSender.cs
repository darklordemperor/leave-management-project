using LeaveManagement.Notifications.Domain;
using LeaveManagement.Shared.Security;
using OpenTelemetry;

namespace LeaveManagement.Notifications;

/// <summary>
/// Sends the emails and push messages that wait in the database, and tries again until they arrive or nobody needs them any
/// more. One can arrive twice, when this stops between sending it and deleting it.
/// </summary>
internal sealed class OutgoingMessageSender(
    IServiceScopeFactory scopeFactory,
    INotificationEmailSender emailSender,
    PushClient pushClient,
    SecretBox secrets,
    NotificationMetrics metrics,
    ILogger<OutgoingMessageSender> logger) : BackgroundService
{
    private const int BatchSize = 10;
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(1);

    /// <summary>Longer than a message can take.</summary>
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(3);

    /// <summary>After the first failure, after the second, and so on. Then every hour.</summary>
    internal static readonly TimeSpan[] RetryDelays =
    [
        TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15),
        TimeSpan.FromHours(1)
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
                logger.LogError(ex, "Failed to send waiting emails and push messages; trying again.");
            }
        }
    }

    /// <summary>Returns how many messages it tried.</summary>
    public async Task<int> SendDueAsync(DateTime now, CancellationToken cancellationToken)
    {
        // Looking every few seconds would fill the traces with nothing
        using var quiet = SuppressInstrumentationScope.Begin();
        await using var scope = scopeFactory.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IOutgoingMessageRepository>();
        var due = await repository.TakeDueAsync(now, now + Lease, BatchSize, cancellationToken);
        await Task.WhenAll(due.Select(message => SendAsync(message, now, cancellationToken)));
        metrics.EmailsMeasured(await repository.FindOldestDelayedEmailAsync(cancellationToken));
        return due.Count;
    }

    private async Task SendAsync(OutgoingMessage message, DateTime now, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IOutgoingMessageRepository>();
        if (now >= message.ExpiresAt)
        {
            await GiveUpAsync("it is too old");
            return;
        }

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(Timeout);
            if (!await TrySendAsync(scope.ServiceProvider, message, timeout.Token))
            {
                await GiveUpAsync("TWO_FACTOR_KEY changed since it was written");
                return;
            }

            await repository.DeleteAsync(message.Id, cancellationToken);
        }
        catch (MessageRefusedException ex)
        {
            await GiveUpAsync(ex.Message);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            var next = now + RetryDelays[Math.Min(message.Attempts, RetryDelays.Length) - 1];
            if (next >= message.ExpiresAt)
            {
                await GiveUpAsync(ex.Message);
                return;
            }

            logger.LogWarning(
                "{Channel} {Id} failed on attempt {Attempt}, next one at {Next:u}: {Error}",
                message.Channel, message.Id, message.Attempts, next, ex.Message);
            await repository.RetryAtAsync(message.Id, next, cancellationToken);
        }

        async Task GiveUpAsync(string reason)
        {
            await repository.DeleteAsync(message.Id, cancellationToken);
            if (message.Channel == OutgoingChannel.Email)
            {
                metrics.EmailFailed();
            }

            logger.LogError(
                "Gave up {Channel} {Id} after {Attempts} attempts: {Reason}",
                message.Channel, message.Id, message.Attempts, reason);
        }
    }

    /// <summary>Returns false when nobody can read the message any more.</summary>
    private async Task<bool> TrySendAsync(
        IServiceProvider services,
        OutgoingMessage message,
        CancellationToken cancellationToken)
    {
        if (message.Channel == OutgoingChannel.Email)
        {
            if (OutgoingMessages.Read<EmailContent>(message, secrets) is not { } email)
            {
                return false;
            }

            await emailSender.SendAsync(email.Address, email.Subject, email.PlainText, email.Html, cancellationToken);
            return true;
        }

        if (OutgoingMessages.Read<PushContent>(message, secrets) is not { } push)
        {
            return false;
        }

        var subscriptions = services.GetRequiredService<IPushSubscriptionRepository>();
        // Gone when the user turned it off meanwhile
        if (await subscriptions.FindAsync(push.SubscriptionId, cancellationToken) is { } subscription
            && !await pushClient.SendAsync(subscription, push.Payload, cancellationToken))
        {
            await subscriptions.DeleteAsync(subscription.Id, cancellationToken);
        }

        return true;
    }
}

/// <summary>Trying again would not help.</summary>
internal sealed class MessageRefusedException(string message) : Exception(message);
