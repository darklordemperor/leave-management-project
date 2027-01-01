using System.Diagnostics.Metrics;
using LeaveManagement.Shared.Observability;

namespace LeaveManagement.Notifications;

internal sealed class NotificationMetrics
{
    private long deadLetters;
    private long emailFailures;

    public NotificationMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(Telemetry.Name);
        // Observable, so it starts at 0: Prometheus does not see an increase when a counter first appears with 1
        meter.CreateObservableCounter(
            "leave.events.dead_lettered",
            () => Interlocked.Read(ref deadLetters),
            description: "Leave events that could not be turned into a notification");
        meter.CreateObservableCounter(
            "leave.notifications.email_failures",
            () => Interlocked.Read(ref emailFailures),
            description: "Notification emails that failed delivery after retries");
    }

    public void EventDeadLettered() => Interlocked.Increment(ref deadLetters);
    public void EmailFailed() => Interlocked.Increment(ref emailFailures);
}
