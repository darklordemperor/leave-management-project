using System.Diagnostics.Metrics;
using LeaveManagement.Shared.Observability;

namespace LeaveManagement.Leave;

internal sealed class LeaveMetrics
{
    private readonly Counter<long> operations;
    private long expiryFailures;
    private long maintenanceFailures;

    public LeaveMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(Telemetry.Name);
        operations = meter.CreateCounter<long>(
            "leave.operations", description: "Changes of leave requests by operation and result");

        // Observable, so it starts at 0: Prometheus does not see an increase when a counter first appears with 1
        meter.CreateObservableCounter(
            "leave.expiry.failures",
            () => Interlocked.Read(ref expiryFailures),
            description: "Runs of the expiry job that ended with an error");
        meter.CreateObservableCounter(
            "leave.maintenance.failures",
            () => Interlocked.Read(ref maintenanceFailures),
            description: "Accounts, carried-over days, and old files that the maintenance job could not handle");
    }

    public void Operation(string operation, LeaveOperationStatus result, int count = 1)
    {
        operations.Add(count, new("operation", operation), new("result", result.ToString()));
    }

    public void ExpiryFailed() => Interlocked.Increment(ref expiryFailures);

    public void MaintenanceFailed() => Interlocked.Increment(ref maintenanceFailures);
}
