# Modular Monolith (โมโนลิธแบบแบ่งโมดูล)

[README](../../../README.th.md#สถาปัตยกรรมระบบ) · [คู่มือฉบับเดินเรื่อง](../concepts.md#ภาพรวมสถาปัตยกรรม) · สถาปัตยกรรมระบบ

## ทำไมต้องแยก ASP.NET Core API เดียวออกเป็น 5 โมดูล โดยไม่แยกเป็นหลายเซิร์ฟเวอร์?

เมื่อระบบเติบโตขึ้น ทีมพัฒนาต้องการขอบเขตความรับผิดชอบที่ชัดเจนระหว่างระบบผู้ใช้ ระบบใบลา ระบบแจ้งเตือน และระบบผู้ดูแล หากแยกออกเป็น Microservices 4 ตัวทันที จะเกิดความหน่วงของเครือข่าย ปัญหา Distributed Transaction และภาระการ Deploy หลายบริการ แต่หากรวมทุกอย่างไว้ในโฟลเดอร์เดียวโดยไร้ขอบเขต โค้ดจะพันกันจนแก้ส่วนแจ้งเตือนแล้วเผลอไปแตะตารางรหัสผ่านได้

**Modular Monolith** แก้ปัญหานี้ด้วยการรันเป็นโปรแกรมเดียว (`LeaveManagement.API`) และใช้ฐานข้อมูล PostgreSQL ชุดเดียว แต่แบ่งซอร์สโค้ดออกเป็น 5 โปรเจกต์ .NET ที่แยกขาดจากกันภายใต้ `backend/Modules/` แต่ละโมดูลเป็นเจ้าของ Schema ใน PostgreSQL, Endpoints, Services, Repositories และ Domain Entities ของตนเอง และสื่อสารข้ามโมดูลผ่าน `Contracts/` สาธารณะหรือ Kafka Events เท่านั้น

```mermaid
flowchart TD
    Host["LeaveManagement.API Host\n(Program.cs + Modules.cs)"]
    Admin["Admin\n(ไม่มี Schema ของตัวเอง)"]
    Notif["Notifications\n(schema: notifications)"]
    Leave["Leave\n(schema: leave)"]
    Identity["Identity\n(schema: identity)"]
    Shared["Shared\n(schema: messaging)"]

    Host --> Admin
    Host --> Notif
    Host --> Leave
    Host --> Identity
    Host --> Shared

    Admin --> Identity
    Admin --> Leave
    Leave --> Identity
    Notif -. "LeaveEvent (Kafka)" .-> Leave
```

*หมายเหตุ: ทุกโมดูลทางธุรกิจยังเรียกใช้ `Shared` สำหรับโครงสร้างพื้นฐานทางเทคนิค (`ApiResults`, `AppDbContext`, `ITransactionRunner`, `IOutbox`) ซึ่งละลูกศรไว้เพื่อให้แผนภาพอ่านง่าย*

## การทำงานในโปรเจกต์นี้

[Modules.cs · L9–29](../../../backend/LeaveManagement.API/Modules.cs#L9-L29)

```csharp
/// <summary>The only place that knows all modules.</summary>
public static class Modules
{
    public static IServiceCollection AddModules(this IServiceCollection services, IConfiguration configuration)
    {
        return services
            .AddSharedModule()
            .AddIdentityModule(configuration)
            .AddLeaveModule()
            .AddNotificationsModule(configuration)
            .AddAdminModule();
    }

    public static void MapModules(this IEndpointRouteBuilder app)
    {
        app.MapIdentityModule();
        app.MapLeaveModule();
        app.MapNotificationsModule();
        app.MapAdminModule();
    }
}
```

`LeaveManagement.API` ทำหน้าที่เป็น **Composition Root** เพียงอย่างเดียว `Modules.cs` เป็นไฟล์เดียวที่รู้จักทั้ง 5 โมดูลเพื่อลงทะเบียน DI (`Add...Module`) และผูก Minimal API routes (`Map...Module`) โดยไม่มี Business Logic อยู่ในโปรเจกต์ Host เลย

[LeaveManagementDbContext.cs · L6–9](../../../backend/LeaveManagement.API/Data/LeaveManagementDbContext.cs#L6-L9)

```csharp
/// <summary>Puts the tables of all modules together, so that there is one history of migrations.</summary>
public sealed class LeaveManagementDbContext(
    DbContextOptions<LeaveManagementDbContext> options,
    IEnumerable<IModuleModel> modules) : AppDbContext(options, modules);
```

เนื่องจากแต่ละโมดูลลงทะเบียน `IModuleModel` (`IdentityModel`, `LeaveModel`, `NotificationsModel`, `MessagingModel`) เข้ากับ `AppDbContext` ทำให้สามารถทำ PostgreSQL Transaction ข้ามโมดูลแบบ Atomic ได้เมื่อจำเป็นจริง ๆ เช่น การสร้างแถวใน `identity."Users"` พร้อมกับ `leave."EmployeeProfiles"` ตอนสมัครสมาชิก โดยยังคงแยกตารางไว้คนละ Schema อย่างชัดเจน

## จะเกิดอะไรขึ้นเมื่อเกิดข้อผิดพลาด?

- **เผลอผูกมัดข้ามโมดูล**: หากนักพัฒนาพยายามเรียกใช้ Repository หรือ Entity ของโมดูลอื่นโดยตรง คอมไพเลอร์ C# จะไม่ยอมให้คอมไพล์ เพราะทุกอย่างนอก `Contracts/` เป็น `internal`
- **ข้อแลกเปลี่ยนด้านการขยายระบบ**: เนื่องจากทุกโมดูลรันในคอนเทนเนอร์เดียวกัน จึงไม่สามารถขยายจำนวนอินสแตนซ์ของ `Notifications` แยกจาก `Leave` ได้ ระบบจึงใช้วิธีขยาย API ทั้งก้อนในแนวนอนผ่าน Docker Compose (`BACKEND_REPLICAS` ค่าเริ่มต้น `2`) แล้วประสานงานร่วมกันด้วย PostgreSQL Advisory Locks, Kafka Consumer Groups และ Redis

## วิธีตรวจสอบ

รันชุดทดสอบสถาปัตยกรรมเพื่อยืนยันการอ้างอิงระหว่างโปรเจกต์และการแยก Schema:

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~ModuleBoundaryTests"
```

ผลลัพธ์ที่คาดหวัง: ชุดทดสอบ `ModuleBoundaryTests` ผ่านทั้งหมด ยืนยันว่าไม่มีโมดูลใดอ้างอิงโมดูลที่ไม่ได้รับอนุญาตหรือเปิดเผย Type นอก `Contracts/`

หัวข้อที่เกี่ยวข้อง · [ขอบเขตและสัญญาของโมดูล](module-contracts-and-boundaries.md) · [ความเป็นเจ้าของ Schema และ Migrations](schema-ownership-and-migrations.md)

---

ก่อนหน้า · [คู่มือฉบับเดินเรื่อง](../concepts.md) · ถัดไป · [ขอบเขตและสัญญาของโมดูล](module-contracts-and-boundaries.md)
