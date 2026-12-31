# ขอบเขตและสัญญาของโมดูล (Module Contracts and Boundaries)

[README](../../../README.th.md#สถาปัตยกรรมระบบ) · [คู่มือฉบับเดินเรื่อง](../concepts.md#ภาพรวมสถาปัตยกรรม) · สถาปัตยกรรมระบบ

## อะไรที่ป้องกันไม่ให้โมดูลหนึ่งแอบเข้าไปอ่านตารางหรือโค้ดภายในของอีกโมดูลหนึ่ง?

ในระบบ Monolith ทั่วไป บริการใดก็สามารถฉีด Repository อื่นหรือ `JOIN` ตารางข้ามโดเมนได้ เมื่อเวลาผ่านไป ทางลัดอย่างการ `JOIN` ตาราง `identity."Users"` จากใน `LeaveRequestRepository` จะทำให้แก้ไขโครงสร้างข้อมูลผู้ใช้ไม่ได้โดยไม่ทำให้ระบบใบลาพังตามไปด้วย

โปรเจกต์นี้บังคับใช้ **ขอบเขตโมดูลทั้งตอนคอมไพล์และตอนทดสอบ** ทุกคลาสนอกโฟลเดอร์ `Contracts/` (ยกเว้นคลาสลงทะเบียน `*Module`) ถูกประกาศเป็น `internal` การสื่อสารข้ามโมดูลต้องทำผ่านอินเทอร์เฟซสาธารณะ (`IUserDirectory`, `IStaffDirectory`, `INewUserHandler`) หรือผ่าน Kafka Event (`LeaveEvent`) เท่านั้น

```mermaid
flowchart LR
    subgraph Allowed["ทิศทางการพึ่งพาที่อนุญาต (ไม่มีวงกลม)"]
        Admin --> Identity
        Admin --> Leave
        Leave --> Identity
        Notifications -->|Contracts เท่านั้น| Leave
    end
    Tests["ModuleBoundaryTests.cs"] -. "ตรวจสอบ Assembly,\nExported Types, Schemas,\nForeign Keys" .-> Allowed
```

## การทำงานในโปรเจกต์นี้

[ModuleBoundaryTests.cs · L21–29](../../../backend/LeaveManagement.API.Tests/Architecture/ModuleBoundaryTests.cs#L21-L29)

```csharp
    /// <summary>Every module and the modules it may use. Add a line here only on purpose, and never a circle.</summary>
    private static readonly Dictionary<Type, Type[]> Allowed = new()
    {
        [typeof(SharedModule)] = [],
        [typeof(IdentityModule)] = [typeof(SharedModule)],
        [typeof(LeaveModule)] = [typeof(SharedModule), typeof(IdentityModule)],
        [typeof(NotificationsModule)] = [typeof(SharedModule), typeof(LeaveModule)],
        [typeof(AdminModule)] = [typeof(SharedModule), typeof(IdentityModule), typeof(LeaveModule)]
    };
```

`ModuleBoundaryTests` ระบุกราฟการพึ่งพาแบบไร้ทางวน (DAG) ที่อนุญาตไว้อย่างชัดเจน หากมีใครเพิ่ม Project Reference จาก `Identity` ไปหา `Leave` หรือจาก `Notifications` ไปหา `Identity` เทสต์ `A_module_uses_only_the_modules_it_may` จะแจ้งเตือนทันที

[ModuleBoundaryTests.cs · L54–78](../../../backend/LeaveManagement.API.Tests/Architecture/ModuleBoundaryTests.cs#L54-L78)

```csharp
    [Theory]
    [MemberData(nameof(Modules))]
    public void A_module_shows_others_only_its_contracts(Type module)
    {
        if (module == typeof(SharedModule))
        {
            return; // Everything public there is for the modules
        }

        var name = module.Assembly.GetName().Name;
        var leaks = module.Assembly.GetExportedTypes()
            .Where(type => type != module && type.Namespace != $"{name}.Contracts")
            .Select(type => type.FullName);

        Assert.Empty(leaks);
    }

    [Fact]
    public void Every_table_is_in_the_schema_of_its_module()
    {
        using var db = NewContext();

        Assert.All(db.Model.GetEntityTypes(), entity =>
            Assert.Equal(Schemas[entity.ClrType.Assembly], entity.GetSchema()));
    }

    [Fact]
    public void No_foreign_key_leaves_its_module()
    {
        using var db = NewContext();

        Assert.All(db.Model.GetEntityTypes().SelectMany(entity => entity.GetForeignKeys()), key =>
            Assert.Equal(key.DeclaringEntityType.GetSchema(), key.PrincipalEntityType.GetSchema()));
    }
```

ชุดทดสอบเหล่านี้ตรวจสอบทั้ง Assembly ที่คอมไพล์แล้วและ Metadata ของ EF Core (`IModel`):
1. ห้ามมี Public Type นอก Namespace `<Module>.Contracts` (ยกเว้นคลาส `*Module`)
2. ทุก Entity ต้องอยู่ใน PostgreSQL Schema ของโมดูลเจ้าของ (`identity`, `leave`, `notifications`, `messaging`)
3. ห้ามมี Foreign Key ชี้ข้ามไปยัง Schema อื่น

## จะเกิดอะไรขึ้นเมื่อเกิดข้อผิดพลาด?

- **เปลี่ยนคลาส `internal` เป็น `public`**: เทสต์ `A_module_shows_others_only_its_contracts` จะไม่ผ่านทันทีเมื่อรัน `dotnet test`
- **เพิ่ม Foreign Key ข้าม Schema**: เทสต์ `No_foreign_key_leaves_its_module` จะไม่ผ่าน
- **Raw SQL**: `Raw_SQL_names_only_tables_of_its_module` อ่านข้อความ SQL ในซอร์สโค้ดของแต่ละโมดูลด้วย และล้มเหลวเมื่อมีการระบุ Schema ของโมดูลอื่น แต่หาเจอเฉพาะชื่อที่เขียนไว้ใน SQL ตรง ๆ ไม่ใช่ชื่อที่ประกอบขึ้นตอนโปรแกรมทำงาน

## วิธีตรวจสอบ

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~ModuleBoundaryTests"
```

ผลลัพธ์ที่คาดหวัง: เทสต์สถาปัตยกรรมทั้งหมดผ่านโดยไม่ต้องรอฐานข้อมูล PostgreSQL

หัวข้อที่เกี่ยวข้อง · [Modular Monolith](modular-monolith.md) · [Testcontainers และ Architecture Tests](testcontainers-and-architecture-tests.md)

---

ก่อนหน้า · [Modular Monolith](modular-monolith.md) · ถัดไป · [โครงสร้างผลลัพธ์ API และการจัดการข้อผิดพลาด](api-envelope-and-error-handling.md)
