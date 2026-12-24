using System.Collections.Concurrent;
using System.Text;
using Confluent.Kafka;
using LeaveManagement.API.Data;
using LeaveManagement.API.Domain.Entities;
using LeaveManagement.API.Observability;
using OpenTelemetry;

namespace LeaveManagement.API.Messaging;

/// <summary>
/// Brings the events of the outbox to Kafka. While Kafka is down they wait in the database, and the API keeps working.
/// An event can arrive twice, when this stops between sending it and marking it: consumers skip ids they know.
/// </summary>
public sealed class OutboxPublisher(
    IServiceScopeFactory scopeFactory,
    IProducer<string, string> producer,
    OutboxSignal signal,
    LeaveMetrics metrics,
    ILogger<OutboxPublisher> logger) : BackgroundService
{
    private const int BatchSize = 500;
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan CleanupInterval = TimeSpan.FromHours(1);
    private static readonly TimeSpan KeepPublished = TimeSpan.FromDays(7);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var nextCleanup = DateTime.UtcNow;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var allSent = await PublishPendingAsync(stoppingToken);

                if (DateTime.UtcNow >= nextCleanup)
                {
                    await DeleteOldAsync(stoppingToken);
                    nextCleanup = DateTime.UtcNow + CleanupInterval;
                }

                if (allSent)
                {
                    await signal.WaitAsync(PollInterval, stoppingToken);
                    continue;
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Failed to publish the events of the outbox; trying again.");
            }

            await Task.Delay(RetryDelay, stoppingToken);
        }
    }

    /// <summary>Returns false when Kafka did not take every event.</summary>
    public async Task<bool> PublishPendingAsync(CancellationToken cancellationToken)
    {
        // Looking every second would fill the traces with nothing
        using var quiet = SuppressInstrumentationScope.Begin();
        await using var scope = scopeFactory.CreateAsyncScope();
        var outbox = scope.ServiceProvider.GetRequiredService<IOutboxRepository>();
        var transactions = scope.ServiceProvider.GetRequiredService<ITransactionRunner>();

        while (true)
        {
            var backlog = await outbox.GetBacklogAsync(cancellationToken);
            metrics.OutboxMeasured(backlog.Count, backlog.OldestCreatedAt);
            if (backlog.Count == 0)
            {
                return true;
            }

            // Sends from inside the transaction, against the usual rule: sending twice is allowed here
            var (found, sent) = await transactions.RunAsync(async token =>
            {
                if (!await outbox.TryLockForPublishingAsync(token))
                {
                    return (0, 0);
                }

                var events = await outbox.ListUnpublishedAsync(BatchSize, token);
                var published = await SendAsync(events, token);
                await outbox.MarkPublishedAsync(published, DateTime.UtcNow, token);
                return (events.Count, published.Count);
            }, cancellationToken);

            if (found == 0)
            {
                return true;
            }

            if (sent < found)
            {
                return false;
            }
        }
    }

    private async Task DeleteOldAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var outbox = scope.ServiceProvider.GetRequiredService<IOutboxRepository>();
        var deleted = await outbox.DeletePublishedBeforeAsync(DateTime.UtcNow - KeepPublished, cancellationToken);
        if (deleted > 0)
        {
            logger.LogInformation("Deleted {Count} old events from the outbox.", deleted);
        }
    }

    /// <summary>Employees do not wait for each other, but the events of one go out one after the other.</summary>
    private async Task<IReadOnlyCollection<long>> SendAsync(
        IReadOnlyList<OutboxEvent> events,
        CancellationToken cancellationToken)
    {
        ConcurrentBag<long> sent = [];
        ConcurrentBag<string> errors = [];

        await Task.WhenAll(events.GroupBy(e => e.Key).Select(async eventsOfOne =>
        {
            foreach (var next in eventsOfOne)
            {
                using var traced = SuppressInstrumentationScope.Begin(false);
                using var activity = LeaveTraces.StartPublish(next.Type, next.TraceParent);
                try
                {
                    await producer.ProduceAsync(KafkaTopics.Events, ToMessage(next, activity?.Id), cancellationToken);
                    sent.Add(next.Sequence);
                }
                catch (KafkaException ex)
                {
                    // The later ones must not overtake it
                    errors.Add(ex.Error.Reason);
                    break;
                }
            }
        }));

        if (errors.TryPeek(out var error))
        {
            logger.LogWarning(
                "Kafka took {Sent} of {Count} events, the others wait in the outbox: {Error}", sent.Count, events.Count, error);
        }

        return sent;
    }

    private static Message<string, string> ToMessage(OutboxEvent source, string? traceParent)
    {
        var headers = new Headers();
        if ((traceParent ?? source.TraceParent) is { } trace)
        {
            headers.Add(LeaveTraces.Header, Encoding.UTF8.GetBytes(trace));
        }

        return new Message<string, string> { Key = source.Key, Value = source.Payload, Headers = headers };
    }
}
