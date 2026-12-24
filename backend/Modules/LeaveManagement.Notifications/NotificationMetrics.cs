using System.Diagnostics.Metrics;
using LeaveManagement.Shared.Observability;

namespace LeaveManagement.Notifications;

internal sealed class NotificationMetrics
{
    private long deadLetters;

    public NotificationMetrics(IMeterFactory meterFactory)
    {
        // Observable, so it starts at 0: Prometheus does not see an increase when a counter first appears with 1
        meterFactory.Create(Telemetry.Name).CreateObservableCounter(
            "leave.events.dead_lettered",
            () => Interlocked.Read(ref deadLetters),
            description: "Leave events that could not be turned into a notification");
    }

    public void EventDeadLettered() => Interlocked.Increment(ref deadLetters);
}
