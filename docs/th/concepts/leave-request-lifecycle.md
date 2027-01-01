# วงจรชีวิตใบลา (Leave Request Lifecycle)

[README](../../../README.th.md#สถานะของใบลา-state-machine) · [คู่มือฉบับเดินเรื่อง](../concepts.md#ขั้นตอนที่-2-การยื่นและแก้ไขใบลา) · โดเมนใบลาและการทำงานพร้อมกัน

## ใบลาเปลี่ยนสถานะจาก Pending ไปเป็น Approved, Rejected, Cancelled หรือ Expired โดยรักษาความถูกต้องของวันลาคงเหลือได้อย่างไร?

สมมติสุดามีวันลาพักร้อนคงเหลือ 10 วัน แล้วยื่นใบลา 3 วัน หากระบบรอจนผู้จัดการอนุมัติก่อนค่อยหักวันลา สุดาอาจยื่นใบลา 3 วันติดกัน 4 ฉบับขณะที่ทั้งหมดยังเป็น `Pending` จนวันลาติดลบได้

ระบบจึง **หักวันลาทันทีที่ยื่นคำขอ** (ลดวันลาพักร้อนจาก 10 เหลือ 7 ขณะที่ใบลาเป็น `Pending`) ใบลาทุกฉบับเริ่มต้นที่ `Pending` และเปลี่ยนไปเป็น `Approved`, `Rejected`, `Cancelled` หรือ `Expired` มีเพียง `Approved` ที่เปลี่ยนได้อีกครั้งเป็น `Cancelled` เมื่อพนักงานขอก่อนเริ่มลาและผู้จัดการตกลง โดยกรณี `Rejected`, `Cancelled` และ `Expired` จะคืนวันลาที่กันไว้กลับเข้า `EmployeeProfile`

```mermaid
stateDiagram-v2
    [*] --> Pending: พนักงานยื่นใบลา\n(หักวันลาพักร้อน/ป่วยทันที)
    Pending --> Pending: พนักงานแก้ไขใบลา\n(คืนวันเก่าแล้วหักวันใหม่)
    Pending --> Pending: ผู้จัดการอนุมัติการลายาว\nฝ่ายบุคคลต้องอนุมัติด้วย
    Pending --> Approved: ผู้จัดการอนุมัติ\n(คงการหักวันลา)
    Pending --> Rejected: ผู้จัดการปฏิเสธพร้อมเหตุผล\n(คืนวันลา)
    Pending --> Cancelled: พนักงานยกเลิก\n(คืนวันลา)
    Pending --> Expired: งานพื้นหลังรายชั่วโมง\n(คืนวันลา)
    Approved --> Approved: พนักงานขอยกเลิก\nหรือผู้จัดการไม่ตกลง
    Approved --> Cancelled: ผู้จัดการตกลงให้ยกเลิก\n(คืนวันลา)
    Approved --> [*]
    Rejected --> [*]
    Cancelled --> [*]
    Expired --> [*]
```

*หมายเหตุ: การลาแบบ `Personal` (ลากิจ) และประเภทที่ HR เพิ่มโดยไม่กำหนดวันต่อปี ไม่หักและไม่คืนโควตาวันลา ระบบนับเฉพาะวันทำงานของแต่ละคน คือวันจันทร์ถึงวันศุกร์เว้นแต่ HR กำหนดเป็นอย่างอื่น (`LeaveRequest.CountWorkingDays`, `WorkWeek`) และบันทึกผลไว้ใน `LeaveRequest.Days` ใบลาจึงคืนวันลาเท่ากับที่หักไปเสมอ*

## การทำงานในโปรเจกต์นี้

[EmployeeProfile.cs · L26–71](../../../backend/Modules/LeaveManagement.Leave/Domain/EmployeeProfile.cs#L26-L71)

```csharp
    /// <summary>Takes the days from the balance, or returns false and changes nothing when there are too few.</summary>
    public bool TryTakeLeave(LeaveTypeDefinition leaveType, decimal days)
    {
        switch (leaveType.Name)
        {
            case LeaveType.Annual when AnnualLeaveBalance >= days:
                AnnualLeaveBalance -= days;
                return true;
            case LeaveType.Sick when SickLeaveBalance >= days:
                SickLeaveBalance -= days;
                return true;
            case LeaveType.Annual or LeaveType.Sick:
                return false;
        }

        if (leaveType.DefaultDays is not { } defaultDays)
        {
            return true;
        }

        var left = OtherLeaveBalances.GetValueOrDefault(leaveType.Name, defaultDays);
        if (left < days)
        {
            return false;
        }

        OtherLeaveBalances[leaveType.Name] = left - days;
        return true;
    }

    public void GiveLeaveBack(string leaveType, decimal days)
    {
        switch (leaveType)
        {
            case LeaveType.Annual:
                AnnualLeaveBalance += days;
                break;
            case LeaveType.Sick:
                SickLeaveBalance += days;
                break;
            // Taking the leave added the type, unless it has no balance
            case var other when OtherLeaveBalances.TryGetValue(other, out var left):
                OtherLeaveBalances[other] = left + days;
                break;
        }
    }
```

ตรรกะการหักและคืนวันลาอยู่ใน Domain Entity `EmployeeProfile` โดยตรง พนักงานใหม่เริ่มต้นด้วยวันลาพักร้อน `10` วัน และลาป่วย `5` วัน เมื่อพนักงานแก้ไขใบลาที่ยัง `Pending` (`UpdateAsync`) เซอร์วิสจะเรียก `GiveLeaveBack` สำหรับจำนวนวันเดิมแล้วเรียก `TryTakeLeave` สำหรับจำนวนวันใหม่ภายใน Transaction ที่ล็อกไว้เดียวกัน

[LeaveModel.cs · L14–20](../../../backend/Modules/LeaveManagement.Leave/LeaveModel.cs#L14-L20)

```csharp
        modelBuilder.Entity<EmployeeProfile>(entity =>
        {
            entity.ToTable("EmployeeProfiles", table => table.HasCheckConstraint(
                "CK_EmployeeProfiles_LeaveBalances",
                """
                "AnnualLeaveBalance" >= 0 AND "SickLeaveBalance" >= 0
                """));
```

ฐานข้อมูล PostgreSQL ทำหน้าที่เป็นแนวป้องกันด่านสุดท้ายด้วย Check Constraint `CK_EmployeeProfiles_LeaveBalances` เพื่อรับประกันว่าไม่มีบั๊กหรือคำสั่ง SQL ใดทำให้วันลาติดลบได้

## จะเกิดอะไรขึ้นเมื่อเกิดข้อผิดพลาด?

- **วันลาคงเหลือไม่พอ**: `CreateAsync` หรือ `UpdateAsync` ตอบกลับ `422 Unprocessable Entity` พร้อมโค้ด `INSUFFICIENT_BALANCE` และ Rollback Transaction
- **เปลี่ยนสถานะผิดเงื่อนไข**: การพยายามอนุมัติ ปฏิเสธ แก้ไข หรือยกเลิกใบลาที่ไม่ได้อยู่ในสถานะ `Pending` จะได้ `409 Conflict` พร้อมโค้ด `INVALID_STATE` ส่วนการขอยกเลิกใบลาที่อนุมัติแล้วมี `LEAVE_STARTED` และ `CANCELLATION_PENDING` เพิ่ม
- **Activity Log**: ทุกการเปลี่ยนแปลง รวมถึงการยกเลิกและการหมดอายุ จะบันทึกลง `leave."ActivityLogs"` สำหรับ HRAdmin ตรวจสอบ และส่ง `LeaveEvent` เข้า Kafka
- **การยกเลิกใน UI**: `EmployeeLeaveComponent` แสดงปุ่มยกเลิกสำหรับใบลาที่ `Pending` และให้ยืนยันก่อน ส่วนใบลาที่อนุมัติแล้วและยังไม่เริ่มมีปุ่มขอยกเลิกแทน หากผู้จัดการตัดสินใจไปก่อนแล้ว API จะตอบ `409` และหน้าจอจะโหลดรายการใหม่

## วิธีตรวจสอบ

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~LeaveRequestEndpointTests|FullyQualifiedName~LeaveRequestUpdateTests"
```

ผลลัพธ์ที่คาดหวัง: เทสต์ยืนยันการยื่น แก้ไข อนุมัติ ปฏิเสธ (ตรวจความยาวเหตุผล 10–1000 ตัวอักษร) ยกเลิก การคืนวันลา และการปฏิเสธเมื่อใบลาอยู่ในสถานะสุดท้าย

หัวข้อที่เกี่ยวข้อง · [โควตาการลาพร้อมกันของทีม](team-leave-limit.md) · [งานพื้นหลังหมดอายุใบลา](background-expiry-job.md)

---

ก่อนหน้า · [การหมุนเวียน Refresh Token](refresh-token-rotation.md) · ถัดไป · [โควตาการลาพร้อมกันของทีม](team-leave-limit.md)
