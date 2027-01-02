using System.Text.Json;
using System.Text.Json.Serialization;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Messaging;

namespace LeaveManagement.Leave.Contracts;

public enum LeaveEventType
{
    Requested,
    Updated,
    Cancelled,
    Approved,
    Rejected,
    Expired,
    Reminder,
    /// <summary>An employee asks to cancel approved leave. The recipient is the manager.</summary>
    CancellationRequested,
    /// <summary>The approved leave is cancelled.</summary>
    CancellationApproved,
    /// <summary>The leave stays approved.</summary>
    CancellationDeclined,
    /// <summary>HR entered approved leave for the employee.</summary>
    Recorded,
    /// <summary>HR cancelled leave that HR entered.</summary>
    RecordCancelled,
    /// <summary>A public holiday was added on a day of the leave, which costs less now.</summary>
    DaysReturned,
    /// <summary>The leave is cancelled, because it was after the last working day.</summary>
    CancelledAfterLastDay,
    /// <summary>The leave ends earlier, on the last working day.</summary>
    ShortenedToLastDay,
    /// <summary>
    /// Annual days of the year before expire soon. Not about a request, so its id is empty. Both dates are the last day on
    /// which they can be used.
    /// </summary>
    CarryOverReminder,
    /// <summary>The manager approved long leave, and now HR has to approve it too.</summary>
    ForwardedToHr,
    /// <summary>The same for HR. The recipient is an HR admin.</summary>
    SecondApprovalNeeded,
    /// <summary>Somebody wrote a comment. Its text is private, so it is not in here.</summary>
    CommentAdded,
    /// <summary>
    /// An employee wants time off for overtime. Not about a request for leave, so its id is empty. Both dates are the day of
    /// the overtime, and the recipient is who decides.
    /// </summary>
    OvertimeRequested,
    /// <summary>The employee gets the time off. The end date is the last day on which it can be taken.</summary>
    OvertimeApproved,
    OvertimeRejected
}

/// <summary>
/// What happened to a leave request, as other programs may read it from Kafka. Only ever add optional fields. The reason
/// of the employee is left out on purpose, because it can be about their health.
/// </summary>
/// <param name="Id">The same when an event is delivered again, so consumers can skip it.</param>
/// <param name="Type">What happened.</param>
/// <param name="LeaveRequestId">The leave request.</param>
/// <param name="EmployeeId">Its owner. Events of one employee arrive in order.</param>
/// <param name="LeaveType">Type of leave.</param>
/// <param name="StartDate">First day.</param>
/// <param name="EndDate">Last day.</param>
/// <param name="ExpiryDays">Days the request may stay pending.</param>
/// <param name="RejectionReason">Reason of the manager, when rejected.</param>
/// <param name="OccurredAt">Time of the change in UTC.</param>
/// <param name="RecipientUserId">Who gets the notification, when it is not the employee.</param>
/// <param name="LeaveTypeTh">Thai name of the type, only in events for the manager.</param>
/// <param name="ReturnedDays">Days the employee got back, only in <see cref="LeaveEventType.DaysReturned"/>.</param>
/// <param name="CarriedOverDays">Days that expire, only in <see cref="LeaveEventType.CarryOverReminder"/>.</param>
/// <param name="OvertimeDays">Days off for overtime, only in the events about it.</param>
/// <param name="Days">Working days that the leave costs. Missing in older events and in those that are not about a request.</param>
public sealed record LeaveEvent(
    Guid Id,
    LeaveEventType Type,
    Guid LeaveRequestId,
    Guid EmployeeId,
    string LeaveType,
    DateOnly StartDate,
    DateOnly EndDate,
    int ExpiryDays,
    string? RejectionReason,
    DateTime OccurredAt,
    Guid? RecipientUserId = null,
    string? LeaveTypeTh = null,
    decimal? ReturnedDays = null,
    decimal? CarriedOverDays = null,
    decimal? OvertimeDays = null,
    decimal? Days = null)
{
    /// <summary>The topic of Kafka with every leave event.</summary>
    public const string Topic = "leave-events";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
        RespectRequiredConstructorParameters = true
    };

    internal static LeaveEvent From(
        LeaveRequest request,
        LeaveEventType type,
        DateTime occurredAt,
        Guid? recipientUserId = null,
        string? leaveTypeTh = null,
        decimal? returnedDays = null)
    {
        return new LeaveEvent(
            Guid.CreateVersion7(),
            type,
            request.Id,
            request.EmployeeId,
            request.LeaveType,
            request.StartDate,
            request.EndDate,
            // The window stamped on the request, so a later LEAVE_REQUEST_EXPIRE_DAYS change does not misreport it
            (int)Math.Round((request.ExpiresAt - request.CreatedAt).TotalDays),
            request.RejectionReason,
            occurredAt,
            recipientUserId,
            leaveTypeTh,
            returnedDays,
            Days: request.Days);
    }

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    /// <exception cref="JsonException">The text is not a leave event.</exception>
    public static LeaveEvent FromJson(string? json)
    {
        return JsonSerializer.Deserialize<LeaveEvent>(json ?? "null", JsonOptions)
               ?? throw new JsonException("The message is empty");
    }
}

internal static class LeaveEventOutbox
{
    public static void Add(this IOutbox outbox, LeaveEvent leaveEvent)
    {
        outbox.Add(new OutboxMessage(
            leaveEvent.Id,
            LeaveEvent.Topic,
            leaveEvent.Type.ToString(),
            leaveEvent.EmployeeId.ToString(),
            leaveEvent.ToJson(),
            leaveEvent.OccurredAt));
    }
}
