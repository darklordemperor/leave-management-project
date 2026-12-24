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
    }

    public long TransactionRetries => Interlocked.Read(ref transactionRetries);

    public void Operation(string operation, LeaveOperationStatus result, int count = 1)
    {
        operations.Add(count, new("operation", operation), new("result", result.ToString()));
    }

    public void TransactionRetried() => Interlocked.Increment(ref transactionRetries);

    public void ExpiryFailed() => Interlocked.Increment(ref expiryFailures);
}
