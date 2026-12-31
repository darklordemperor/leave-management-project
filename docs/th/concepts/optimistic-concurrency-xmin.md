# Optimistic Concurrency ด้วย xmin (Optimistic Concurrency with xmin)

[README](../../../README.th.md#การจัดการการทำงานพร้อมกัน-concurrency) · [คู่มือฉบับเดินเรื่อง](../concepts.md#ขั้นตอนที่-4-การพิจารณาของผู้จัดการและการตรวจเวอร์ชัน) · โดเมนใบลาและการทำงานพร้อมกัน

## PostgreSQL `xmin` ป้องกันไม่ให้ผู้จัดการอนุมัติใบลาที่พนักงานเพิ่งแก้ไขไปได้อย่างไร?

Row Lock ปกป้องข้อมูลระหว่างที่เซิร์ฟเวอร์กำลังประมวลผล แต่เราไม่สามารถถือล็อกฐานข้อมูลค้างไว้ระหว่างที่ "สมชาย" (ผู้จัดการ) เปิดอ่านหน้าจออยู่ 2 นาที สมมติสมชายเปิดดูใบลาของสุดาที่ขอลา 2 วันในเดือนมีนาคม (`version = 42`) ก่อนสมชายจะกด **Approve** สุดาแก้ไขใบลาฉบับเดิมเป็น 5 วันในเดือนเมษายน (`version` เปลี่ยนเป็น `43`) หากไม่ตรวจเวอร์ชัน สมชายจะเผลออนุมัติ 5 วันที่ตนเองไม่เคยเห็น

PostgreSQL ดูแลคอลัมน์ระบบ 32 บิตที่ซ่อนอยู่ชื่อ **`xmin`** บนทุกแถวโดยอัตโนมัติ และเปลี่ยนค่าทุกครั้งที่มีการ `UPDATE` EF Core ผูก `LeaveRequest.Version` (`uint`) เข้ากับ `xmin` ผ่าน `.IsRowVersion()` ฝั่ง Client ส่งค่า `version` ที่อ่านมากลับไป หากค่า `Version` ของแถวที่ล็อกไว้ไม่ตรงกัน API จะปฏิเสธด้วย `409 CONCURRENT_MODIFICATION`

```mermaid
sequenceDiagram
    participant E as พนักงาน (สุดา)
    participant M as ผู้จัดการ (สมชาย)
    participant API as LeaveRequestService
    participant DB as leave."LeaveRequests"

    M->>API: GET /api/leave-requests (เห็น version=42, 2 วัน)
    E->>API: PUT /api/leave-requests/{id} (version=42, แก้เป็น 5 วัน)
    API->>DB: ล็อกแถว -> Version==42 -> UPDATE (xmin เป็น 43)
    API-->>E: 200 OK (version=43)
    M->>API: PATCH /api/leave-requests/{id}/approve?version=42
    API->>DB: ล็อกแถว -> อ่านได้ Version==43
    API-->>M: 409 CONCURRENT_MODIFICATION
```

## การทำงานในโปรเจกต์นี้

[LeaveModel.cs · L65–69](../../../backend/Modules/LeaveManagement.Leave/LeaveModel.cs#L65-L69)

```csharp
            entity.Property(request => request.IdempotencyKey).HasMaxLength(128);
            entity.Property(request => request.Reason).HasMaxLength(LeaveRequest.MaxReasonLength);
            entity.Property(request => request.RejectionReason).HasMaxLength(LeaveRequest.MaxReasonLength);
            entity.Property(request => request.Version).IsRowVersion();
        });
```

ใน Npgsql EF Core 10 การเรียก `.IsRowVersion()` บนพร็อพเพอร์ตี้ `uint` จะผูกกับคอลัมน์ระบบ `xmin` ของ PostgreSQL โดยตรง ไม่ต้องเพิ่มคอลัมน์ใหม่ในตารางหรือเขียน Trigger นับเวอร์ชันเอง

[LeaveRequestService.cs · L144–147](../../../backend/Modules/LeaveManagement.Leave/LeaveRequestService.cs#L144-L147)

```csharp
            if (leaveRequest.Version != request.Version)
            {
                return LeaveOperationResult<LeaveRequestResponse>.Conflict(ChangedMeanwhile);
            }
```

ใน `UpdateAsync` (`PUT /api/leave-requests/{id}`) จำเป็นต้องส่ง `request.Version` เสมอ ส่วนใน `ApproveAsync` และ `RejectAsync` (`DecideAsync`) ค่า `version` เป็นทางเลือก (`?version=` สำหรับ approve และฟิลด์ `version` ใน body สำหรับ reject) เพื่อรองรับ Client รุ่นเก่า ขณะที่ `LeaveRequestStore` ของ Angular ส่ง `version` ไปทุกครั้งเพื่อป้องกันการตัดสินใจจากข้อมูลเก่า

## จะเกิดอะไรขึ้นเมื่อเกิดข้อผิดพลาด?

- **เวอร์ชันไม่ตรง**: ตอบกลับ `409 Conflict` พร้อม `{ "code": "CONCURRENT_MODIFICATION", "message": "Concurrent modification, please retry" }`
- **การย้อนกลับฝั่ง Frontend**: `LeaveRequestStore.approveOptimistic` จะคืนแถวใบลาที่ซ่อนไปชั่วคราวกลับมาแสดงในตารางทันที พร้อมข้อความ `"Please refresh and retry"`
- **ไม่ส่ง `version` ตอนอนุมัติ/ปฏิเสธ**: หากเรียก API ตรงโดยไม่ระบุ `version` ระบบจะตัดสินใจตามข้อมูลปัจจุบันของใบลาที่ยัง `Pending`

## วิธีตรวจสอบ

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~LeaveRequestUpdateTests"
```

ผลลัพธ์ที่คาดหวัง: เทสต์ยืนยันว่าการแก้ไขหรืออนุมัติ/ปฏิเสธด้วย `version` เก่าจะคืนค่า `409 CONCURRENT_MODIFICATION` และจะสำเร็จเมื่อส่ง `version` ล่าสุด

หัวข้อที่เกี่ยวข้อง · [Pessimistic Locking และการป้องกัน Deadlock](pessimistic-locking-and-deadlocks.md) · [Optimistic UI และการกรองปฏิทิน](optimistic-ui-and-date-filtering.md)

---

ก่อนหน้า · [Pessimistic Locking และการป้องกัน Deadlock](pessimistic-locking-and-deadlocks.md) · ถัดไป · [Idempotency และการป้องกันวันลาซ้อนทับ](idempotency-and-overlap-protection.md)
