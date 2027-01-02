using System.Diagnostics.Metrics;
using LeaveManagement.Shared.Observability;

namespace LeaveManagement.Notifications;

internal sealed class NotificationMetrics
{
    private long deadLetters;
    private long emailFailures;
    private long webhookFailures;
    private DateTime? oldestDelayedEmail;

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
            description: "Emails that were given up after retries");
        meter.CreateObservableGauge(
            "leave.notifications.email.delay",
            () => oldestDelayedEmail is { } oldest ? Math.Max(0, (DateTime.UtcNow - oldest).TotalSeconds) : 0,
            unit: "s",
            description: "How long the oldest email has been waiting for the mail server");
        meter.CreateObservableCounter(
            "leave.webhooks.failures",
            () => Interlocked.Read(ref webhookFailures),
            description: "Messages for webhooks that were given up after the last attempt");
    }

    public void EventDeadLettered() => Interlocked.Increment(ref deadLetters);
    public void EmailFailed() => Interlocked.Increment(ref emailFailures);
    public void EmailsMeasured(DateTime? oldestDelayed) => oldestDelayedEmail = oldestDelayed;
    public void WebhookFailed() => Interlocked.Increment(ref webhookFailures);
}
