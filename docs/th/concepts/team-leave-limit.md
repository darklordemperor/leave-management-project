# โควตาการลาพร้อมกันของทีม (Team Leave Limit)

[README](../../../README.th.md#โควตาการลาพร้อมกันของทีม) · [คู่มือฉบับเดินเรื่อง](../concepts.md#ขั้นตอนที่-3-โควตาการลาของทีมและการทำงานพร้อมกัน) · โดเมนใบลาและการทำงานพร้อมกัน

## ผู้จัดการจำกัดจำนวนคนในทีมที่ลาพร้อมกันในวันเดียวกันโดยไม่บล็อกการลาป่วยได้อย่างไร?

ทีมวิศวกรรมขนาด 5 คนไม่สามารถให้สมาชิก 4 คนลาพักร้อนในวันอังคารเดียวกันได้ แต่หากนับจำนวนคนแบบไม่ล็อกในหน่วยความจำ เมื่อเพื่อนร่วมทีม 2 คนกด **Submit** พร้อมกันในเสี้ยววินาที ระบบจะยอมให้ทั้งคู่ผ่านเกินโควตา

ผู้จัดการสามารถกำหนดค่า `MaxAwayPerDay` บน `ManagerProfile` ของตน (`PUT /api/team/leave-limit` หรือส่ง `null` หากไม่จำกัด) ทุกครั้งที่พนักงานในทีมยื่นหรือแก้ไขใบลาประเภท `Annual` หรือ `Personal` API จะล็อกแถวโปรไฟล์ของผู้จัดการ (`SELECT ... FOR UPDATE`) นับจำนวนเพื่อนร่วมทีมที่มีใบลาสถานะ `Pending` หรือ `Approved` (ที่ไม่ใช่ลาป่วย) และปฏิเสธด้วย `409 TEAM_DAY_FULL` พร้อมระบุวันที่เต็ม

```mermaid
flowchart TD
    Req["พนักงานยื่นหรือแก้ไขใบลา"] --> IsSick{"เป็นประเภทที่ไม่นับโควตา\n(Sick หรือที่ HR ตั้งไว้)\nหรือไม่มีผู้จัดการ?"}
    IsSick -->|ใช่| Skip["ข้ามการตรวจโควตาทีม"]
    IsSick -->|ไม่ใช่| LockMgr["ล็อก ManagerProfile\n(SELECT ... FOR UPDATE)"]
    LockMgr --> HasCap{"กำหนด MaxAwayPerDay ไว้?"}
    HasCap -->|ไม่กำหนด| Skip
    HasCap -->|กำหนด| Scan["TeamCalendar.FirstFullDay\n(นับเพื่อนร่วมทีมที่ Pending + Approved)"]
    Scan -->|พบวันที่เต็ม| Err["409 TEAM_DAY_FULL\n(แจ้งวันที่เต็มวันแรก)"]
    Scan -->|ยังมีที่ว่าง| Reserve["จองสิทธิ์ทันที\n(Pending นับรวมในโควตา)"]
```

## การทำงานในโปรเจกต์นี้

[TeamCalendar.cs · L9–37](../../../backend/Modules/LeaveManagement.Leave/Domain/TeamCalendar.cs#L9-L37)

```csharp
/// <summary>
/// Free days of the employee who asks and public holidays are never full. Who is on leave counts as away on every day of it.
/// </summary>
internal static class TeamCalendar
{
    /// <summary>The first day of a period on which the most people allowed are away already.</summary>
    public static DateOnly? FirstFullDay(
        IReadOnlyCollection<AwayPeriod> away,
        DateOnly startDate,
        DateOnly endDate,
        int maxAwayPerDay,
        IReadOnlySet<DateOnly>? holidays = null,
        int workingDays = WorkWeek.MondayToFriday)
    {
        // The number of people only grows on a day when somebody leaves, so the other days need no look. A period can be long.
        // Who leaves on a free day or holiday is missed from the next working day on
        return away
            .Select(period => period.StartDate)
            .Where(day => day > startDate)
            .Append(startDate)
            .Select(day => FirstWorkingDayFrom(day, endDate, holidays, workingDays))
            .Where(day => day.HasValue)
            .Select(day => day!.Value)
            .Distinct()
            .Order()
            .Where(day => away.Count(period => period.Contains(day)) >= maxAwayPerDay)
            .Select(day => (DateOnly?)day)
            .FirstOrDefault();
    }
```

แทนที่จะวนลูปตรวจทุกวันปฏิทินในช่วงการลาที่อาจยาวหลายสัปดาห์ `TeamCalendar.FirstFullDay` ตรวจเฉพาะ `startDate` และวันเริ่มต้น (`StartDate`) ของใบลาเพื่อนร่วมทีมที่ซ้อนทับในช่วง `[startDate, endDate]` เพราะจำนวนคนลาจะเพิ่มขึ้นได้เฉพาะวันที่เริ่มมีการลาใหม่เท่านั้น วันที่ผู้ขอลาไม่ได้ทำงานและวันหยุดไม่มีวันเต็ม หากวันเริ่มลาตรงกับวันเหล่านี้ ระบบจะตรวจที่วันทำงานถัดไปแทน ทุกคนทำงานวันจันทร์ถึงวันศุกร์ เว้นแต่ HR กำหนดเป็นอย่างอื่น

[TeamRepository.cs · L23–49](../../../backend/Modules/LeaveManagement.Leave/TeamRepository.cs#L23-L49)

```csharp
    public async Task<ManagerProfile?> LockManagerProfileAsync(Guid userId, CancellationToken cancellationToken)
    {
        var profiles = await dbContext.ManagerProfiles
            .FromSql($"""SELECT * FROM leave."ManagerProfiles" WHERE "UserId" = {userId} FOR UPDATE""")
            .ToListAsync(cancellationToken);
        return profiles.SingleOrDefault();
    }

    public async Task<IReadOnlyList<AwayPeriod>> ListAwayAsync(
        Guid managerId,
        DateOnly from,
        DateOnly to,
        Guid employeeId,
        CancellationToken cancellationToken)
    {
        var team = dbContext.EmployeeProfiles.Where(profile => profile.ManagerId == managerId);
        var withoutLimit = dbContext.LeaveTypes.Where(type => !type.CountsForTeamLimit);
        return await dbContext.LeaveRequests
            .Where(request =>
                (request.Status == LeaveRequestStatus.Pending || request.Status == LeaveRequestStatus.Approved)
                && request.LeaveType != LeaveType.Sick
                && !withoutLimit.Any(type => type.Name == request.LeaveType)
                && request.EmployeeId != employeeId
                && request.StartDate <= to
                && request.EndDate >= from
                && team.Any(profile => profile.UserId == request.EmployeeId))
            .Select(request => new AwayPeriod(request.StartDate, request.EndDate))
            .ToListAsync(cancellationToken);
    }
```

`ListAwayAsync` ไม่นับประเภทที่ HR ตั้งว่าไม่นับโควตาด้วย `LockManagerProfileAsync` จัดลำดับคำขอยื่นลาทั้งหมดของทีมเดียวกันให้เข้าคิวตรวจทีละรายการ `ListAwayAsync` ข้าม `Sick` leave และใบลาของพนักงานผู้ยื่นเอง และใช้ Partial Index บน `("EmployeeId", "EndDate") WHERE "Status" IN (0, 1)` เพื่อคิวรีให้เร็วที่สุดขณะถือล็อก

## จะเกิดอะไรขึ้นเมื่อเกิดข้อผิดพลาด?

- **วันที่เต็มแล้ว**: ตอบกลับ `409 Conflict` พร้อมโค้ด `TEAM_DAY_FULL` และข้อความ `"Too many people of your team are away on yyyy-MM-dd"` โดยไม่หักวันลาของพนักงาน
- **ผู้จัดการลดโควตาในภายหลัง**: `TeamService.SetLimitAsync` ล็อก `ManagerProfile` เพื่อให้คำขอที่กำลังตรวจอยู่จบก่อน ใบลาที่ `Pending` หรือ `Approved` อยู่ก่อนแล้วจะยังคงสิทธิ์เดิมไว้ ไม่ถูกยกเลิกอัตโนมัติ
- **Constraint ในฐานข้อมูล**: `CK_ManagerProfiles_MaxAwayPerDay` บังคับว่าหากกำหนดค่า ต้องมากกว่า `0` เสมอ

## วิธีตรวจสอบ

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~TeamLeaveLimitTests"
```

ผลลัพธ์ที่คาดหวัง: เทสต์ยืนยันว่าเพื่อนร่วมทีมที่ยื่นลาพร้อมกันจะไม่มีทางเกิน `MaxAwayPerDay`, การลาป่วยข้ามขีดจำกัดได้, วันที่ไม่ได้ทำงานไม่มีวันเต็ม, การยกเลิก/ปฏิเสธคืนสิทธิ์ให้ทีม และ `/api/leave-availability` แสดงวันที่เต็มถูกต้อง

หัวข้อที่เกี่ยวข้อง · [Pessimistic Locking และการป้องกัน Deadlock](pessimistic-locking-and-deadlocks.md) · [Optimistic UI และการกรองปฏิทิน](optimistic-ui-and-date-filtering.md)

---

ก่อนหน้า · [วงจรชีวิตใบลา](leave-request-lifecycle.md) · ถัดไป · [Pessimistic Locking และการป้องกัน Deadlock](pessimistic-locking-and-deadlocks.md)
