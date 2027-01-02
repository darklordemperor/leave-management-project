# สัญญาข้อมูล Leave Event และการปฏิบัติการ (Leave Event Contract & Operations)

[README](../../../README.th.md#ระบบอีเวนต์-events) · [คู่มือฉบับเดินเรื่อง](../concepts.md#ขั้นตอนที่-5-อีเวนต์แบบอะซิงโครนัสและการแจ้งเตือนสด)

เอกสารนี้อธิบายสัญญาข้อมูลของ Kafka Event ที่กำหนดไว้ใน [LeaveEvent.cs](../../../backend/Modules/LeaveManagement.Leave/Contracts/LeaveEvent.cs) และถูกอ่านโดย [LeaveEventConsumer.cs](../../../backend/Modules/LeaveManagement.Notifications/LeaveEventConsumer.cs)

## Topics และ Consumer Groups

| ทรัพยากร | ชื่อ | จำนวน Partition / หน้าที่ |
| --- | --- | --- |
| Topic หลัก | `leave-events` | 3 Partitions (`KAFKA_NUM_PARTITIONS: 3`) เก็บทุกการเปลี่ยนแปลงสถานะใบลา |
| Dead-Letter Topic | `leave-events.notifications.dlt` | เก็บอีเวนต์ที่แปลง JSON ไม่ได้ หรือล้มเหลวครบ 4 ครั้ง (ที่ไม่ใช่ปัญหา DB ชั่วคราว) แนบ Header `error` |
| Consumer Group | `leave-notifications` | ใช้ร่วมกันระหว่าง API ทุก Replica (`SessionTimeoutMs = 10_000`, `EnableAutoOffsetStore = false`) |
| Partition Key | `EmployeeId` (UUID string) | รักษาลำดับอีเวนต์ต่อพนักงานคนเดียวกันทั้งใน `OutboxPublisher` และ Kafka Partition |

## ประเภทอีเวนต์ (Event Types)

| `type` | สร้างโดย | กลายเป็นการแจ้งเตือนหรือไม่? |
| --- | --- | --- |
| `Requested` | `LeaveRequestService.CreateAsync` | ไม่ |
| `Updated` | `LeaveRequestService.UpdateAsync` | ไม่ |
| `Cancelled` | `LeaveRequestService.CancelAsync` | ไม่ |
| `Approved` | `LeaveRequestService.ApproveAsync` | ใช่ (`RequestApproved`) |
| `Rejected` | `LeaveRequestService.RejectAsync` | ใช่ (`RequestRejected`) |
| `Expired` | `LeaveRequestExpiryService.ProcessExpiredRequestsAsync` | ใช่ (`RequestExpired`) |
| `CancellationRequested` | `LeaveRequestService.RequestCancellationAsync` | ใช่ ส่งถึงผู้จัดการ (`CancellationRequested`) |
| `CancellationApproved` | `LeaveRequestService.ApproveCancellationAsync` | ใช่ (`CancellationApproved`) |
| `CancellationDeclined` | `LeaveRequestService.DeclineCancellationAsync` | ใช่ (`CancellationDeclined`) |
| `Recorded` | `LeaveRequestService.CreateAsync` | ใช่ (`LeaveRecorded`) |
| `RecordCancelled` | `LeaveRequestService.CancelRecordedAsync` | ใช่ (`LeaveRecordCancelled`) |
| `DaysReturned` | `HolidayService` | ใช่ (`LeaveDaysReturned`) |
| `CancelledAfterLastDay` | `LeavingService` | ใช่ (`LeaveAfterLastDay`) |
| `ShortenedToLastDay` | `LeavingService` | ใช่ (`LeaveAfterLastDay`) |
| `CarryOverReminder` | `LeaveMaintenanceService` | ใช่ (`CarryOverReminder`) ไม่เกี่ยวกับใบลาใด `leaveRequestId` จึงเป็นศูนย์ทั้งหมด `carriedOverDays` บอกจำนวนวัน และวันที่ทั้งสองคือวันสุดท้ายที่ใช้ได้ |
| `ForwardedToHr` | `LeaveRequestService.ApproveAsync` | ใช่ (`ForwardedToHr`). ผู้จัดการอนุมัติการลายาวแล้ว ส่งถึงพนักงาน |
| `SecondApprovalNeeded` | `LeaveRequestService.ApproveAsync` | ใช่ (`SecondApprovalNeeded`). ส่งถึง HRAdmin ทุกคน |
| `CommentAdded` | `LeaveCommentService` | ใช่ (`CommentAdded`). ส่งถึงผู้อื่นในการสนทนา โดยไม่มีข้อความ |
| `OvertimeRequested` | `OvertimeService` | ใช่ (`OvertimeRequested`). ส่งถึงผู้จัดการหรือ HRAdmin โดย `leaveRequestId` เป็นศูนย์ทั้งหมด `overtimeDays` บอกจำนวนวัน และวันเริ่มคือวันที่ทำงานล่วงเวลา |
| `OvertimeApproved` | `OvertimeService` | ใช่ (`OvertimeApproved`). เหมือนด้านบน ส่งถึงพนักงาน วันสิ้นสุดคือวันสุดท้ายที่ใช้ได้ |
| `OvertimeRejected` | `OvertimeService` | ใช่ (`OvertimeRejected`). เหมือนด้านบน พร้อมเหตุผล |

`recipientUserId` เป็นฟิลด์ Optional ที่บอกว่าใครได้รับการแจ้งเตือน หากไม่มีคือพนักงาน

## ตัวอย่าง Payload จำลอง (`Approved`)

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

| Header | วัตถุประสงค์ |
| --- | --- |
| `traceparent` | W3C Trace Context ที่ส่งต่อจาก HTTP Request ผ่าน `messaging."OutboxEvents"` ไปถึง `LeaveEventConsumer` |
| `error` *(เฉพาะ DLT)* | ข้อความ Exception ต้นเหตุที่ทำให้อีเวนต์ถูกย้ายมา `leave-events.notifications.dlt` |

## กฎการวิวัฒนาการ Schema และความเป็นส่วนตัว

- **ความเข้ากันได้ย้อนหลัง**: เพิ่มได้เฉพาะฟิลด์แบบ **Optional** ใน `LeaveEvent` เท่านั้น เพราะอาจมีอีเวนต์รุ่นเก่าค้างอยู่ใน `OutboxEvents` หรือ Kafka
- **ประเภทการลาเป็นข้อความ**: `leaveType` คือชื่อภาษาอังกฤษ และ HR เพิ่มประเภทได้ จึงอย่าคาดว่ามีรายการตายตัว ส่วน `leaveTypeTh` เป็นฟิลด์ Optional ที่มีชื่อภาษาไทยสำหรับอีเมล
- **การแปลง Enum**: `JsonStringEnumConverter(allowIntegerValues: false)` บังคับใช้ชื่อข้อความ (`"Approved"`)
- **ประเภทอีเวนต์ใหม่**: Instance รุ่นเก่าอ่านไม่ได้และจะย้ายไป Dead-Letter ซึ่งเกิดขึ้นชั่วครู่ระหว่างอัปเดต หลังจากนั้น HR ลองอีเวนต์เหล่านี้อีกครั้งได้
- **ความเป็นส่วนตัว**: จงใจไม่รวมฟิลด์ `Reason` และ `CancellationReason` ของพนักงาน ข้อความของความคิดเห็น และเหตุผลของการทำงานล่วงเวลาใน `LeaveEvent` เพราะอาจมีข้อมูลสุขภาพหรือข้อมูลอ่อนไหว

## Webhooks

`LeaveEventHandler` เปลี่ยนอีเวนต์เหล่านี้เป็นข้อความถึง [Webhook](../../../README.md#webhooks) ของ HR ด้วย: `Approved` และ `Recorded` เป็น `leave.approved` การเปลี่ยนการลาที่อนุมัติแล้วเป็น `leave.changed` และการยกเลิกเป็น `leave.cancelled` ฟิลด์ Optional `days` บอกว่าการลานั้นใช้กี่วัน

## คำสั่งตรวจสอบและ Replay ที่ปลอดภัย

HR เห็น Dead Letter ในหน้าผู้ดูแลระบบ ("การแจ้งเตือนที่ล้มเหลว") และลองอีกครั้งได้ที่นั่น หรือดูสำเนาใน Kafka (กด `Ctrl+C` เพื่อหยุด):

```bash
docker exec leave-management-kafka /opt/kafka/bin/kafka-console-consumer.sh \
  --bootstrap-server localhost:29092 \
  --topic leave-events.notifications.dlt \
  --from-beginning \
  --property print.headers=true
```

ส่งอีเวนต์ซ้ำหลังแก้ต้นเหตุแล้ว (ปลอดภัยด้วยกลไกกันซ้ำ `ON CONFLICT ("Id") DO NOTHING`):

```sql
UPDATE messaging."OutboxEvents"
SET "PublishedAt" = NULL
WHERE "EventId" = '<event-uuid>';
```

## การทดสอบสัญญาข้อมูล

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~EventDeliveryTests|FullyQualifiedName~OutboxPublisherTests"
```
