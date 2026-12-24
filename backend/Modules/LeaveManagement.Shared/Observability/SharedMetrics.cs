using System.Diagnostics.Metrics;

namespace LeaveManagement.Shared.Observability;

/// <summary>Name of the meters and traces of all modules.</summary>
public static class Telemetry
{
    public const string Name = "LeaveManagement";
}

/// <summary>What the metrics of ASP.NET Core, EF Core, and Npgsql cannot know about transactions and the outbox.</summary>
internal sealed class SharedMetrics
{
    private long transactionRetries;
    private int outboxPending;
    private DateTime? outboxOldest;

    public SharedMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(Telemetry.Name);

        // Observable, so it starts at 0: Prometheus does not see an increase when a counter first appears with 1
        meter.CreateObservableCounter(
            "leave.transaction.retries",
            () => TransactionRetries,
            description: "Transactions that ran again after a deadlock or a lost connection");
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

    public void TransactionRetried() => Interlocked.Increment(ref transactionRetries);

    public void OutboxMeasured(int pending, DateTime? oldest)
    {
        Volatile.Write(ref outboxPending, pending);
        outboxOldest = oldest;
    }
}
