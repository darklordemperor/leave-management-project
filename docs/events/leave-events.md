# Leave Event Contract & Operations

[README](../../README.md#events) · [Guided Walkthrough](../concepts.md#step-5-asynchronous-events-and-live-notifications)

This document describes the Kafka event contract defined in [LeaveEvent.cs](../../backend/Modules/LeaveManagement.Leave/Contracts/LeaveEvent.cs) and consumed by [LeaveEventConsumer.cs](../../backend/Modules/LeaveManagement.Notifications/LeaveEventConsumer.cs).

## Topics and Consumer Groups

| Resource | Name | Partitions / Purpose |
| --- | --- | --- |
| Primary topic | `leave-events` | 3 partitions (`KAFKA_NUM_PARTITIONS: 3`). Every leave state change is published here. |
| Dead-letter topic | `leave-events.notifications.dlt` | Stores events that failed JSON parsing or failed 4 non-transient attempts. Includes an `error` header with the base exception message. |
| Consumer group | `leave-notifications` | Shared across all API replicas (`SessionTimeoutMs = 10_000`, `EnableAutoOffsetStore = false`). |
| Partition key | `EmployeeId` (UUID string) | Guarantees per-employee ordering across partitions and inside `OutboxPublisher`. |

## Event Types

| `type` | Emitted by | Becomes a Notification? |
| --- | --- | --- |
| `Requested` | `LeaveRequestService.CreateAsync` | No |
| `Updated` | `LeaveRequestService.UpdateAsync` | No |
| `Cancelled` | `LeaveRequestService.CancelAsync` | No |
| `Approved` | `LeaveRequestService.ApproveAsync` | Yes (`RequestApproved`) |
| `Rejected` | `LeaveRequestService.RejectAsync` | Yes (`RequestRejected`) |
| `Expired` | `LeaveRequestExpiryService.ProcessExpiredRequestsAsync` | Yes (`RequestExpired`) |
| `CancellationRequested` | `LeaveRequestService.RequestCancellationAsync` | Yes, for the manager (`CancellationRequested`) |
| `CancellationApproved` | `LeaveRequestService.ApproveCancellationAsync` | Yes (`CancellationApproved`) |
| `CancellationDeclined` | `LeaveRequestService.DeclineCancellationAsync` | Yes (`CancellationDeclined`) |
| `Recorded` | `LeaveRequestService.CreateAsync` | Yes (`LeaveRecorded`) |
| `RecordCancelled` | `LeaveRequestService.CancelRecordedAsync` | Yes (`LeaveRecordCancelled`) |
| `DaysReturned` | `HolidayService` | Yes (`LeaveDaysReturned`) |
| `CancelledAfterLastDay` | `LeavingService` | Yes (`LeaveAfterLastDay`) |
| `ShortenedToLastDay` | `LeavingService` | Yes (`LeaveAfterLastDay`) |
| `CarryOverReminder` | `LeaveMaintenanceService` | Yes (`CarryOverReminder`). Not about a request: `leaveRequestId` is empty (all zeros), `carriedOverDays` says how many, and both dates are the last day to use them |
| `ForwardedToHr` | `LeaveRequestService.ApproveAsync` | Yes (`ForwardedToHr`). The manager approved long leave, for the employee |
| `SecondApprovalNeeded` | `LeaveRequestService.ApproveAsync` | Yes (`SecondApprovalNeeded`). One for every HR admin |
| `CommentAdded` | `LeaveCommentService` | Yes (`CommentAdded`). One for everybody else in the conversation, without the text |
| `OvertimeRequested` | `OvertimeService` | Yes (`OvertimeRequested`). For the manager or HR. `leaveRequestId` is empty, `overtimeDays` says how many, and the start date is the day of the overtime |
| `OvertimeApproved` | `OvertimeService` | Yes (`OvertimeApproved`). Like above, for the employee. The end date is the last day to take them |
| `OvertimeRejected` | `OvertimeService` | Yes (`OvertimeRejected`). Like above, with the reason |

`recipientUserId` is optional and says who gets the notification. Without it, that is the employee.

## Synthetic Example Payload (`Approved`)

```json
{
  "id": "019b54f0-8a1c-7c4d-9b2e-112233445566",
  "type": "Approved",
  "leaveRequestId": "22222222-2222-2222-2222-222222222222",
  "employeeId": "33333333-3333-3333-3333-333333333333",
  "leaveType": "Annual",
  "startDate": "2027-03-10",
  "endDate": "2027-03-12",
  "expiryDays": 30,
  "rejectionReason": null,
  "occurredAt": "2026-12-25T04:00:00Z"
}
```

### Kafka Headers

| Header | Purpose |
| --- | --- |
| `traceparent` | W3C trace context propagated from the originating HTTP request through `messaging."OutboxEvents"` to `LeaveEventConsumer`. |
| `error` *(DLT only)* | Base exception message explaining why the event was moved to `leave-events.notifications.dlt`. |

## Schema Evolution & Privacy Rules

- **Backward compatibility**: Only add **optional** fields to `LeaveEvent`. Older events without new fields may still be in flight in `OutboxEvents` or Kafka partitions.
- **Leave types are text**: `leaveType` is the English name, and HR can add types, so do not expect a fixed list. `leaveTypeTh` is optional and has the Thai name for emails.
- **Enum serialization**: `JsonStringEnumConverter(allowIntegerValues: false)` enforces string enum values (`"Approved"`).
- **New event types**: An older instance cannot read them and moves them to the dead letters. That happens for a moment during an update; HR can try these events again afterwards.
- **Privacy**: The employee's `Reason` and `CancellationReason`, the text of comments, and the reason for overtime are intentionally excluded from `LeaveEvent` because they may contain sensitive medical or personal details.

## Webhooks

`LeaveEventHandler` also turns these events into messages for the [webhooks](../../README.md#webhooks) of HR: `Approved` and `Recorded` into `leave.approved`, changes of approved leave into `leave.changed`, and cancelled approved leave into `leave.cancelled`. The optional field `days` of the event says what the leave costs now.

## Safe Inspection & Replay Commands

HR admins see dead letters in the admin area ("Notifications that failed") and try them again there. Inspect the copy in Kafka (press `Ctrl+C` to stop):

```bash
docker exec leave-management-kafka /opt/kafka/bin/kafka-console-consumer.sh \
  --bootstrap-server localhost:29092 \
  --topic leave-events.notifications.dlt \
  --from-beginning \
  --property print.headers=true
```

Without the admin area, replay a specific event after fixing its root cause (safe due to `ON CONFLICT ("Id") DO NOTHING` deduplication):

```sql
UPDATE messaging."OutboxEvents"
SET "PublishedAt" = NULL
WHERE "EventId" = '<event-uuid>';
```

## Contract Verification

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~EventDeliveryTests|FullyQualifiedName~OutboxPublisherTests"
```
