# Idempotency และการป้องกันวันลาซ้อนทับ (Idempotency and Overlap Protection)

[README](../../../README.th.md#การจัดการการทำงานพร้อมกัน-concurrency) · [คู่มือฉบับเดินเรื่อง](../concepts.md#ขั้นตอนที่-2-การยื่นและแก้ไขใบลา) · โดเมนใบลาและการทำงานพร้อมกัน

## อะไรที่ป้องกันไม่ให้การกดปุ่มซ้ำหรือเลือกช่วงวันที่ซ้อนกันสร้างใบลาซ้ำซ้อน?

หากสุดากดปุ่ม **Submit** สองครั้งติดกันตอนเน็ตช้า หรือส่งคำขอซ้ำเพราะคำตอบแรกหลุด เธอไม่ควรถูกสร้างใบลาช่วง 10–12 มี.ค. ซ้ำสองใบและถูกหักวันลาเบิ้ล รวมถึงไม่ควรยื่นลาช่วง 10–12 มี.ค. ซ้อนกับ 11–14 มี.ค. แต่หากเธอ **ยกเลิก** ใบลา 10–12 มี.ค. (หรือใบลา **หมดอายุ**) เธอต้องสามารถยื่นลาวันที่ 10–12 มี.ค. ใหม่ได้อีกครั้ง

Backend ใช้เกราะป้องกัน 2 ชั้นภายใน Transaction ที่ล็อก `EmployeeProfile` ไว้แล้ว:
1. **Idempotency Key** แบบ SHA-256 ที่คำนวณจาก `employeeId | leaveType | startDate | endDate` พร้อม **Partial Unique Index** ใน PostgreSQL ที่ยกเว้นแถวสถานะ `Cancelled` และ `Expired`
2. **คิวรีตรวจวันซ้อนทับ** (`existing.StartDate <= endDate && existing.EndDate >= startDate`) กับใบลาที่ยัง Active ของพนักงานคนนั้น

```mermaid
flowchart TD
    Sub["ยื่น / แก้ไขใบลา\n(ล็อก EmployeeProfile แล้ว)"] --> Key["คำนวณ SHA-256 IdempotencyKey\nemployeeId|leaveType|start|end"]
    Key --> Dup{"มีแถว Active ที่มี\nIdempotencyKey เดียวกัน?"}
    Dup -->|มี| C1["409 DUPLICATE_REQUEST"]
    Dup -->|ไม่มี| Ov{"มีแถว Active ที่ช่วงวันที่\nซ้อนทับ StartDate..EndDate?"}
    Ov -->|มี| C2["409 OVERLAPPING_REQUEST"]
    Ov -->|ไม่มี| Save["บันทึกข้อมูล\n(Partial Unique Index คุมซ้ำระดับ DB)"]
```

## การทำงานในโปรเจกต์นี้

[LeaveRequestService.cs · L498–514](../../../backend/Modules/LeaveManagement.Leave/LeaveRequestService.cs#L498-L514)

```csharp
    private async Task<LeaveOperationResult<LeaveRequestResponse>?> FindConflictAsync(
        Guid employeeId,
        string idempotencyKey,
        DateOnly startDate,
        DateOnly endDate,
        Guid? exceptId,
        CancellationToken cancellationToken)
    {
        if (await repository.ExistsByIdempotencyKeyAsync(idempotencyKey, exceptId, cancellationToken))
        {
            return LeaveOperationResult<LeaveRequestResponse>.Conflict("Duplicate request for same leave period");
        }

        return await repository.HasOverlapAsync(employeeId, startDate, endDate, exceptId, cancellationToken)
            ? LeaveOperationResult<LeaveRequestResponse>.Conflict("Overlapping request exists")
            : null;
    }
```

เพราะ `EmployeeProfile` ถูกล็อกด้วย `FOR UPDATE` ก่อนที่ `FindConflictAsync` จะทำงาน คำขอ 2 รายการจากพนักงานคนเดียวกันจึงไม่มีทางหลุดผ่านการตรวจวันซ้อนทับพร้อมกันได้ และเมื่อเป็นการแก้ไขใบลาเดิม `exceptId` จะเว้นใบลาฉบับนั้นไว้ไม่ให้ชนกับตัวเอง

[LeaveModel.cs · L46–51](../../../backend/Modules/LeaveManagement.Leave/LeaveModel.cs#L46-L51)

```csharp
            // A cancelled or expired request does not stop the employee from asking for the same days again
            entity.HasIndex(request => request.IdempotencyKey)
                .IsUnique()
                .HasFilter($"""
                    "Status" NOT IN ({(int)LeaveRequestStatus.Cancelled}, {(int)LeaveRequestStatus.Expired})
                    """);
```

Partial Unique Index นี้ใช้เงื่อนไขเดียวกับ `LeaveRequestRepository.ActiveExcept` (`Status != Cancelled && Status != Expired`) ทำให้ฐานข้อมูลรับประกันความไม่ซ้ำของใบลา Active พร้อมเปิดโอกาสให้ยื่นวันเดิมใหม่ได้หากใบลาเดิมถูกยกเลิกหรือหมดอายุ

## จะเกิดอะไรขึ้นเมื่อเกิดข้อผิดพลาด?

- **คำขอซ้ำเป๊ะ**: คืนค่า `409 Conflict` พร้อมโค้ด `DUPLICATE_REQUEST` (ฝั่ง `LeaveRequestStore` แปลเป็น `"Duplicate request detected"`)
- **ช่วงวันที่ซ้อนทับ**: คืนค่า `409 Conflict` พร้อมโค้ด `OVERLAPPING_REQUEST`
- **ข้อสังเกตเรื่องใบลาที่ถูกปฏิเสธ (`Rejected`)**: เนื่องจาก `ActiveExcept` และ Partial Unique Index ยกเว้นเฉพาะ `Cancelled` และ `Expired` ใบลาที่ถูก `Rejected` จึงยังคงกันไม่ให้ยื่นช่วงวันเดิมหรือซ้อนทับซ้ำได้ (ยืนยันจาก `LeaveRequestRepository.cs#L187-L193`)

## วิธีตรวจสอบ

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~Simultaneous_overlapping_requests_create_only_one|FullyQualifiedName~A_cancelled_request_does_not_block_the_same_days"
```

ผลลัพธ์ที่คาดหวัง: คำขอที่วันซ้อนทับกัน 5 รายการพร้อมกันจะสร้างได้เพียง 1 รายการ (`201 Created`) และอีก 4 รายการได้ `409 Conflict` ส่วนใบลาที่ยกเลิกไปแล้วสามารถยื่นวันเดิมใหม่ได้

หัวข้อที่เกี่ยวข้อง · [Pessimistic Locking และการป้องกัน Deadlock](pessimistic-locking-and-deadlocks.md) · [ดัชนีและแผนการคิวรี](indexes-and-query-plans.md)

---

ก่อนหน้า · [Optimistic Concurrency ด้วย xmin](optimistic-concurrency-xmin.md) · ถัดไป · [งานพื้นหลังหมดอายุใบลา](background-expiry-job.md)
