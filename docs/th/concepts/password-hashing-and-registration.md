# การแฮชรหัสผ่านและการสมัครสมาชิก (Password Hashing and Registration)

[README](../../../README.th.md#ขั้นตอนการสมัครสมาชิก) · [คู่มือฉบับเดินเรื่อง](../concepts.md#ขั้นตอนที่-1-การสมัครสมาชิกและเข้าสู่ระบบ) · การยืนยันตัวตนและความปลอดภัย

## ระบบสมัครสมาชิกแฮชรหัสผ่านด้วย BCrypt และสร้างโปรไฟล์พนักงานข้ามโมดูลใน Transaction เดียวได้อย่างไร?

เมื่อพนักงานใหม่ชื่อ "สุดา" สมัครสมาชิก มี 2 โมดูลที่ต้องบันทึกข้อมูลพร้อมกัน: `Identity` เป็นเจ้าของบัญชีผู้ใช้ (`identity."Users"`) ส่วน `Leave` เป็นเจ้าของ `EmployeeProfile` (ชื่อ แผนก ผู้จัดการ และวันลาตั้งต้น 10 วันลาพักร้อน / 5 วันลาป่วย ใน `leave."EmployeeProfiles"`) หากสร้างบัญชีสำเร็จแต่สร้างโปรไฟล์ล้มเหลว สุดาจะล็อกอินได้แต่ส่งใบลาไม่ได้

ระบบแก้ปัญหานี้โดยไม่ผูก `Identity` เข้ากับ `Leave` โดยตรง: `Identity` แฮชรหัสผ่านด้วย **BCrypt**, เพิ่มแถว `User`, เรียก `INewUserHandler` ทุกตัวที่ลงทะเบียนไว้ (ซึ่ง `Leave` เป็นผู้สร้าง `EmployeeProfile` หรือ `ManagerProfile` ลงใน `AppDbContext` เดียวกัน) แล้วบันทึกทั้งหมดพร้อมกันใน `SaveChangesAsync` ครั้งเดียว

```mermaid
sequenceDiagram
    participant C as ผู้ใช้ (Client)
    participant AS as AuthService (Identity)
    participant H as INewUserHandler (Leave)
    participant DB as PostgreSQL

    C->>AS: POST /api/auth/register
    AS->>AS: ตรวจ registerKey, role (!= HRAdmin), managerUsername
    AS->>AS: BCrypt.HashPassword(password)
    AS->>DB: เตรียมบันทึก identity."Users" + RefreshToken
    AS->>H: handler.HandleAsync(NewUser)
    H->>DB: เตรียมบันทึก leave."EmployeeProfiles" (จำนวนวันตามนโยบายการลา)
    AS->>DB: SaveChangesAsync (Commit ครั้งเดียวแบบ Atomic)
    alt ชื่อผู้ใช้ซ้ำ (Unique Violation)
        DB-->>AS: Postgres 23505 (IX_Users_Username)
        AS-->>C: 400 Username already exists
    else สำเร็จ
        DB-->>AS: บันทึกเรียบร้อย
        AS-->>C: 200 OK + JWT + HttpOnly refreshToken cookie
    end
```

## การทำงานในโปรเจกต์นี้

[AuthService.cs · L14–59](../../../backend/Modules/LeaveManagement.Identity/AuthService.cs#L14-L59)

```csharp
    public async Task<AuthResult> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.RegisterKey))
        {
            throw new BadHttpRequestException("Register key is required.");
        }

        if (!Enum.TryParse<UserRole>(request.Role, ignoreCase: true, out var role) || role is UserRole.HRAdmin)
        {
            throw new BadHttpRequestException("Role must be Manager or Employee.");
        }

        if (await repository.UsernameExistsAsync(request.Username, cancellationToken))
        {
            throw new BadHttpRequestException("Username already exists.");
        }

        var managerId = await ResolveManagerIdAsync(request, role, cancellationToken);
        var now = DateTime.UtcNow;
        var user = new User
        {
            Id = Guid.NewGuid(),
            Username = request.Username,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
            Role = role,
            RegisterKey = request.RegisterKey,
            CreatedAt = now
        };

        repository.AddUser(user);

        var newUser = new NewUser(
            user.Id, role, request.FirstName, request.LastName, request.Department, managerId, now);
        foreach (var handler in newUserHandlers)
        {
            await handler.HandleAsync(newUser, cancellationToken);
        }

        var result = IssueTokens(user);
        if (!await repository.TrySaveNewUserAsync(cancellationToken))
        {
            throw new BadHttpRequestException("Username already exists.");
        }

        return result;
    }
```

สังเกตว่าบทบาท `HRAdmin` ถูกห้ามไม่ให้สมัครเอง บัญชี `HRAdmin` เดียวในระบบคือบัญชีที่ Seed ไว้ใน `IdentityModel` (`hradmin`) รหัสผ่านไม่เคยถูกเก็บเป็นข้อความธรรมดา แต่ผ่าน `BCrypt.Net.BCrypt.HashPassword` และตรวจสอบตอนล็อกอินด้วย `BCrypt.Net.BCrypt.Verify`

[AuthRepository.cs · L164–179](../../../backend/Modules/LeaveManagement.Identity/AuthRepository.cs#L164-L179)

```csharp
    public async Task<bool> TrySaveNewUserAsync(CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "IX_Users_Username"
        })
        {
            return false;
        }
    }
```

แม้จะมีคำขอ 5 รายการสมัครด้วยชื่อผู้ใช้เดียวกันพร้อมกันและผ่านการเช็ก `UsernameExistsAsync` พร้อมกันทั้งหมด ดัชนี `IX_Users_Username` ใน PostgreSQL จะปฏิเสธ 4 รายการที่เหลือด้วย SQLSTATE `23505` ซึ่ง `TrySaveNewUserAsync` แปลงกลับเป็น `400 Bad Request` อย่างสะอาด

## จะเกิดอะไรขึ้นเมื่อเกิดข้อผิดพลาด?

- **ไม่พบชื่อผู้จัดการ**: หากพนักงานระบุ `managerUsername` ที่ไม่ตรงกับผู้ใช้บทบาท `Manager` ระบบจะตอบกลับ `400 Manager username was not found.` โดยไม่บันทึกข้อมูลใด ๆ
- **ต้องมีคำเชิญ**: `registerKey` ต้องเป็นรหัสเชิญจาก HRAdmin ที่ยังไม่ถูกใช้ ยังไม่หมดอายุ และเป็นบทบาทเดียวกัน มิฉะนั้นได้ `400 Invitation code is invalid or expired.`
- **ข้อจำกัดที่ทราบ (Password Policy)**: บัญชีจะถูกล็อกชั่วคราวเมื่อใส่รหัสผิดหลายครั้ง และ Nginx จำกัดการล็อกอินและสมัคร (`10r/m`, burst `10`) ส่วน `PasswordRules` ไม่รับรหัสผ่านที่สั้น พบบ่อย หรือคล้ายชื่อผู้ใช้ แต่ไม่ได้ตรวจกับรายการรหัสผ่านที่รั่วไหลจากบริการภายนอก
- **การยืนยันสองขั้นตอน**: ผู้ใช้เปิดให้ต้องใช้รหัสจากแอปยืนยันตัวตนได้ (`TwoFactorService`, RFC 6238) แต่ละรหัสใช้ได้ครั้งเดียว รหัสผิดนับเหมือนรหัสผ่านผิด และเก็บ Secret แบบเข้ารหัสเพราะ API ต้องอ่านกลับ

## วิธีตรวจสอบ

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~AuthEndpointTests|FullyQualifiedName~Registering_the_same_username_at_the_same_time_creates_one_account"
```

ผลลัพธ์ที่คาดหวัง: เทสต์การสมัครสมาชิก การผูกผู้จัดการ การแข่งกันสมัครชื่อซ้ำ และการล็อกอินผ่านทั้งหมดบน Testcontainers PostgreSQL

หัวข้อที่เกี่ยวข้อง · [JWT และการกำหนดสิทธิ์ตามบทบาท](jwt-and-role-authorization.md) · [การหมุนเวียน Refresh Token](refresh-token-rotation.md)

---

ก่อนหน้า · [โครงสร้างผลลัพธ์ API และการจัดการข้อผิดพลาด](api-envelope-and-error-handling.md) · ถัดไป · [JWT และการกำหนดสิทธิ์ตามบทบาท](jwt-and-role-authorization.md)
