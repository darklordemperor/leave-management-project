using System.Diagnostics.Metrics;
using LeaveManagement.API.LeaveRequests;

namespace LeaveManagement.API.Observability;

/// <summary>What the metrics of ASP.NET Core, EF Core, and Npgsql cannot know.</summary>
public sealed class LeaveMetrics
{
    public const string MeterName = "LeaveManagement";

    private readonly Counter<long> operations;
    private long transactionRetries;
    private long expiryFailures;
    private long deadLetters;
    private int outboxPending;
    private DateTime? outboxOldest;

    public LeaveMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);
        operations = meter.CreateCounter<long>(
            "leave.operations", description: "Changes of leave requests by operation and result");

        // Observable, so they start at 0: Prometheus does not see an increase when a counter first appears with 1
        meter.CreateObservableCounter(
            "leave.transaction.retries",
            () => TransactionRetries,
            description: "Transactions that ran again after a deadlock or a lost connection");
        meter.CreateObservableCounter(
            "leave.expiry.failures",
            () => Interlocked.Read(ref expiryFailures),
            description: "Runs of the expiry job that ended with an error");
        meter.CreateObservableCounter(
            "leave.events.dead_lettered",
            () => Interlocked.Read(ref deadLetters),
            description: "Leave events that could not be turned into a notification");
        meter.CreateObservableGauge(
            "leave.outbox.pending",
            () => Volatile.Read(ref outboxPending),
            description: "Events that Kafka does not have yet");
        // Calculated when it is asked for, so it also grows when the publisher itself hangs
        meter.CreateObservableGauge(
            "leave.outbox.oldest.age",
            () => outboxOldest is { } oldest ? Math.Max(0, (DateTime.UtcNow - oldest).TotalSeconds) : 0,
            unit: "s",
            description: "How long the oldest of them has been waiting");
    }

    public long TransactionRetries => Interlocked.Read(ref transactionRetries);

    public void Operation(string operation, LeaveOperationStatus result, int count = 1)
    {
        operations.Add(count, new("operation", operation), new("result", result.ToString()));
    }

    public void TransactionRetried() => Interlocked.Increment(ref transactionRetries);

    public void ExpiryFailed() => Interlocked.Increment(ref expiryFailures);

    public void EventDeadLettered() => Interlocked.Increment(ref deadLetters);

    public void OutboxMeasured(int pending, DateTime? oldest)
    {
        Volatile.Write(ref outboxPending, pending);
        outboxOldest = oldest;
    }
}
