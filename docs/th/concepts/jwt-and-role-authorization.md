# JWT และการกำหนดสิทธิ์ตามบทบาท (JWT and Role Authorization)

[README](../../../README.th.md#สถาปัตยกรรมระบบ) · [คู่มือฉบับเดินเรื่อง](../concepts.md#ขั้นตอนที่-1-การสมัครสมาชิกและเข้าสู่ระบบ) · การยืนยันตัวตนและความปลอดภัย

## API ตรวจสอบตัวตนผู้เรียกและบังคับใช้สิทธิ์ของ HRAdmin, Manager และ Employee ได้อย่างไร?

เนื่องจาก Docker Compose รัน API แบบ Stateless ไว้ 2 อินสแตนซ์หลัง Nginx ผู้ใช้ที่ล็อกอินกับอินสแตนซ์ที่ 1 อาจส่งคำขอถัดไปเข้าอินสแตนซ์ที่ 2 หากเก็บเซสชันไว้ในหน่วยความจำของเซิร์ฟเวอร์ ผู้ใช้จะหลุดออกจากระบบแบบสุ่ม

ระบบจึงออก **JSON Web Token (JWT)** ที่ลงนามด้วย HMAC-SHA256 (`HS256`) อินสแตนซ์ API ทุกตัวสามารถตรวจสอบลายเซ็น ผู้ออก (`issuer`) ผู้รับ (`audience`) และวันหมดอายุได้ทันทีโดยไม่ต้องคิวรีฐานข้อมูล แล้วอ่าน Claim `sub` (รหัสผู้ใช้) และ `role` (`HRAdmin`, `Manager`, `Employee`) เพื่อตรวจสิทธิ์

```mermaid
flowchart LR
    Client["เบราว์เซอร์\nAuthorization: Bearer <jwt>"] --> API["ASP.NET Core\nJwtBearer Middleware"]
    API -->|ตรวจลายเซ็น HS256,\nissuer, audience, exp| Claims["ClaimsPrincipal\nsub + username + role"]
    Claims --> Endpoint["ตรวจบทบาทที่ Endpoint\nuser.IsRole(...)"]
    Endpoint -->|มีสิทธิ์| Service["Domain Service\n(จำกัดขอบเขตตาม userId/role)"]
    Endpoint -->|บทบาทไม่ตรง| F403["403 FORBIDDEN"]
    API -->|ไม่มีหรือหมดอายุ| U401["401 Unauthorized"]
```

## การทำงานในโปรเจกต์นี้

[TokenService.cs · L30–58](../../../backend/Modules/LeaveManagement.Identity/TokenService.cs#L30-L58)

```csharp
    public string CreateAccessToken(User user, Guid? sessionId = null)
    {
        var secret = SecretOf(configuration);
        var issuer = configuration["JWT_ISSUER"] ?? "LeaveManagementAPI";
        var audience = configuration["JWT_AUDIENCE"] ?? "LeaveManagementClient";
        var expiryMinutes = int.TryParse(configuration["JWT_EXPIRY_MINUTES"], out var minutes) ? minutes : 60;
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));

        var claims = new List<Claim>
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim("username", user.Username),
            new Claim("role", user.Role.ToString())
        };
        if (sessionId is not null)
        {
            claims.Add(new Claim(SessionClaim, sessionId.Value.ToString()));
        }

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(expiryMinutes),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
```

Access Token มีอายุตาม `JWT_EXPIRY_MINUTES` (ค่าเริ่มต้น `60` นาที) และใส่ทั้ง `sub` และ `ClaimTypes.NameIdentifier` เพื่อให้ `Context.UserIdentifier` ของ SignalR ทำงานได้อัตโนมัติ

[IdentityModule.cs · L38–53](../../../backend/Modules/LeaveManagement.Identity/IdentityModule.cs#L38-L53)

```csharp
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateIssuerSigningKey = true,
                    ValidateLifetime = true,
                    ValidIssuer = configuration["JWT_ISSUER"] ?? "LeaveManagementAPI",
                    ValidAudience = configuration["JWT_AUDIENCE"] ?? "LeaveManagementClient",
                    IssuerSigningKeys = TokenService.AcceptedKeys(configuration),
                    NameClaimType = "username",
                    RoleClaimType = "role"
                };
```

การตั้งค่า `options.MapInboundClaims = false` ช่วยคงชื่อ Claim แบบสั้น (`sub`, `username`, `role`) ไว้ไม่ให้ถูกแปลงเป็น URI ยาวแบบเก่า นอกจากการตรวจบทบาทใน Endpoint แล้ว `LeaveRequestService` ยังตรวจ **สิทธิ์ระดับเจ้าของข้อมูล (Object-Level Authorization)** ด้วย เช่น ผู้จัดการจะดู อนุมัติ หรือปฏิเสธได้เฉพาะใบลาของพนักงานที่มี `ManagerId` ตรงกับตนเองเท่านั้น

## จะเกิดอะไรขึ้นเมื่อเกิดข้อผิดพลาด?

- **โทเค็นหมดอายุหรือถูกแก้ไข**: `JwtBearer` ตอบกลับ `401 Unauthorized` ฝั่งเบราว์เซอร์ `authInterceptor` จะดักจับ `401` แล้วเรียก `/api/auth/refresh` หนึ่งครั้ง
- **บทบาทไม่ตรงหรือไม่ใช่ทีมตัวเอง**: Endpoint ตอบกลับ `403 FORBIDDEN` (หรือ `404` สำหรับ `GET /api/leave-requests/{id}` เมื่อไม่มีสิทธิ์ดู เพื่อไม่ให้เปิดเผยว่ามี ID นี้อยู่หรือไม่)
- **WebSocket ของ SignalR**: เบราว์เซอร์ส่ง Header `Authorization` ตอนเปิด WebSocket ไม่ได้ `NotificationsModule` จึงดึงโทเค็นจาก `?access_token=` เฉพาะเส้นทาง `/hubs/notifications` และ Nginx ตัด Query String ออกจาก Access Log (`log_format without_query`) พร้อมตั้ง `error_log` ของ `/hubs/` เป็น `crit` เพื่อกันโทเค็นรั่วลง Log
- **การเปลี่ยนคีย์**: ใช้คีย์ `JWT_SECRET` ร่วมกัน (อย่างน้อย 32 ตัวอักษร) ทั้งลงนามและตรวจสอบ `TokenService.AcceptedKeys` ยอมรับ `JWT_SECRET_PREVIOUS` ด้วย การเปลี่ยนคีย์จึงไม่ทำให้ใครหลุดจากระบบ ยังไม่มีคีย์แบบ Asymmetric/JWKS ส่วนค่า Fallback ในโค้ดใช้ได้เฉพาะเครื่องนักพัฒนา เพราะ `ProductionSecrets` ไม่ยอมให้ API เริ่มทำงานด้วยค่านี้ที่อื่น

## วิธีตรวจสอบ

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~AdminEndpointTests|FullyQualifiedName~LeaveRequestEndpointTests"
```

ผลลัพธ์ที่คาดหวัง: เทสต์ยืนยันว่าพนักงานเรียก Endpoint ของ Manager/HRAdmin ไม่ได้ ผู้จัดการอนุมัติใบลาของทีมอื่นไม่ได้ และคำขอที่ไม่มีโทเค็นจะได้ `401`

หัวข้อที่เกี่ยวข้อง · [การหมุนเวียน Refresh Token](refresh-token-rotation.md) · [การแสดงผลตามบทบาทและเส้นทาง](role-visibility-and-routing.md)

---

ก่อนหน้า · [การแฮชรหัสผ่านและการสมัครสมาชิก](password-hashing-and-registration.md) · ถัดไป · [การหมุนเวียน Refresh Token](refresh-token-rotation.md)
