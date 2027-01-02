using System.Text;
using System.Text.Json;
using Confluent.Kafka;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Shared;
using LeaveManagement.Shared.Observability;
using Npgsql;

namespace LeaveManagement.Notifications;

/// <summary>
/// Turns leave events from Kafka into notifications. An event counts as read only when its notification is saved, or when
/// the event is with the dead letters.
/// </summary>
internal sealed class LeaveEventConsumer(
    IServiceScopeFactory scopeFactory,
    IProducer<string, string> producer,
    IConfiguration configuration,
    NotificationMetrics metrics,
    ILogger<LeaveEventConsumer> logger) : BackgroundService
{
    private const int MaxAttempts = 4;
    private static readonly TimeSpan MaxDelay = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var bootstrapServers = configuration.GetKafkaBootstrapServers();
        await CreateTopicsAsync(bootstrapServers, stoppingToken);

        using var consumer = new ConsumerBuilder<string, string>(new ConsumerConfig
            {
                BootstrapServers = bootstrapServers,
                GroupId = KafkaTopics.NotificationsGroup,
                AutoOffsetReset = AutoOffsetReset.Earliest,
                // When an instance dies, the others take over its events after this time
                SessionTimeoutMs = 10_000,
                // Commits only what StoreOffset released
                EnableAutoOffsetStore = false
            })
            .SetLogHandler((_, message) => logger.LogDebug("Kafka: {Message}", message.Message))
            .SetErrorHandler((_, error) => logger.LogWarning("Kafka: {Error}", error.Reason))
            .Build();
        consumer.Subscribe(LeaveEvent.Topic);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var result = consumer.Consume(stoppingToken);
                    await ProcessAsync(result.Message, stoppingToken);
                    consumer.StoreOffset(result);
                }
                catch (KafkaException ex)
                {
                    // For example after a long retry, when another instance got the partition and the event with it
                    logger.LogWarning("Reading leave events was interrupted: {Error}", ex.Error.Reason);
                    await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
                }
            }
        }
        finally
        {
            consumer.Close();
        }
    }

    private async Task CreateTopicsAsync(string bootstrapServers, CancellationToken cancellationToken)
    {
        while (true)
        {
            try
            {
                await KafkaTopics.CreateAsync(bootstrapServers).WaitAsync(cancellationToken);
                return;
            }
            catch (KafkaException ex)
            {
                logger.LogWarning("Kafka does not answer yet, so notifications have to wait: {Error}", ex.Error.Reason);
                await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);
            }
        }
    }

    private async Task ProcessAsync(Message<string, string> message, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await NotifyAsync(message, cancellationToken);
                return;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                var hopeless = ex is JsonException || (attempt >= MaxAttempts && !IsDatabaseAway(ex));
                if (hopeless && await TryDeadLetterAsync(message, ex, cancellationToken))
                {
                    return;
                }

                logger.LogWarning(ex, "Attempt {Attempt} to handle a leave event failed.", attempt);
                await Task.Delay(Min(TimeSpan.FromSeconds(Math.Pow(2, Math.Min(attempt - 1, 10))), MaxDelay), cancellationToken);
            }
        }
    }

    private async Task NotifyAsync(Message<string, string> message, CancellationToken cancellationToken)
    {
        using var activity = MessageTraces.StartProcess(TraceParentOf(message));
        var leaveEvent = LeaveEvent.FromJson(message.Value);

        await using var scope = scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<LeaveEventHandler>().HandleAsync(leaveEvent, cancellationToken);
    }

    private async Task<bool> TryDeadLetterAsync(Message<string, string> message, Exception reason, CancellationToken cancellationToken)
    {
        try
        {
            // For HR, who can try it again. First, because it is there only once however often this runs
            await using var scope = scopeFactory.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<DeadLetterService>()
                .SaveAsync(message.Value, reason, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            if (IsDatabaseAway(ex))
            {
                return false;
            }

            logger.LogError(ex, "A dead letter could not be saved for HR; it is only in Kafka.");
        }

        var headers = new Headers();
        foreach (var header in message.Headers ?? [])
        {
            headers.Add(header.Key, header.GetValueBytes());
        }

        headers.Add("error", Encoding.UTF8.GetBytes(reason.GetBaseException().Message));

        try
        {
            await producer.ProduceAsync(
                KafkaTopics.DeadLetters,
                new Message<string, string> { Key = message.Key, Value = message.Value, Headers = headers },
                cancellationToken);
        }
        catch (KafkaException ex)
        {
            logger.LogWarning("Kafka did not take a dead letter: {Error}", ex.Error.Reason);
            return false;
        }

        metrics.EventDeadLettered();
        logger.LogError(reason, "A leave event could not be handled and is now with the dead letters.");
        return true;
    }

    /// <summary>Then every event would fail, and waiting is better than giving all of them up.</summary>
    private static bool IsDatabaseAway(Exception? exception)
    {
        for (; exception is not null; exception = exception.InnerException)
        {
            if (exception is NpgsqlException { IsTransient: true })
            {
                return true;
            }
        }

        return false;
    }

    private static string? TraceParentOf(Message<string, string> message)
    {
        return message.Headers is { } headers && headers.TryGetLastBytes(MessageTraces.Header, out var trace)
            ? Encoding.UTF8.GetString(trace)
            : null;
    }

    private static TimeSpan Min(TimeSpan one, TimeSpan other) => one < other ? one : other;
}
