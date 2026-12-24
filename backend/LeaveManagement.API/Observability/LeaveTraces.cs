using System.Diagnostics;

namespace LeaveManagement.API.Observability;

/// <summary>Continues the trace of a request through the outbox and Kafka to the notification.</summary>
public static class LeaveTraces
{
    public const string SourceName = "LeaveManagement";
    public const string Header = "traceparent";

    private static readonly ActivitySource Source = new(SourceName);

    public static Activity? StartPublish(string eventType, string? traceParent)
    {
        return Start($"publish {eventType}", ActivityKind.Producer, traceParent);
    }

    public static Activity? StartProcess(string? traceParent)
    {
        return Start("notify", ActivityKind.Consumer, traceParent);
    }

    private static Activity? Start(string name, ActivityKind kind, string? traceParent)
    {
        ActivityContext.TryParse(traceParent, null, out var parent);
        return Source.StartActivity(name, kind, parent);
    }
}
