# การหมุนเวียน Refresh Token (Refresh Token Rotation)

[README](../../../README.th.md#แผนการคิวรีและดัชนี-query-plans) · [คู่มือฉบับเดินเรื่อง](../concepts.md#ขั้นตอนที่-1-การสมัครสมาชิกและเข้าสู่ระบบ) · การยืนยันตัวตนและความปลอดภัย

## ระบบหมุนเวียน Refresh Token อย่างปลอดภัยด้วย SHA-256 และ HttpOnly Cookie ได้อย่างไร?

Access Token หมดอายุใน 60 นาที การบังคับให้ผู้ใช้พิมพ์รหัสผ่านใหม่ทุกชั่วโมงทำให้ใช้งานลำบาก แต่การออก JWT อายุนานเป็นปีจะทำให้เพิกถอนสิทธิ์ไม่ได้

**Refresh Token** แก้โจทย์นี้: เมื่อล็อกอินหรือสมัครสมาชิก API จะสุ่มข้อมูล 64 ไบต์แบบปลอดภัยทางวิทยาการเข้ารหัส เก็บค่าแฮช **SHA-256** ลงตาราง `identity."RefreshTokens"` (มีอายุตาม `REFRESH_TOKEN_EXPIRY_DAYS` ค่าเริ่มต้น `7` วัน) และส่งโทเค็นจริงกลับไปในคุกกี้แบบ `HttpOnly`, `SameSite=Strict` (และใน Body สำหรับ Client ที่ไม่ใช่เบราว์เซอร์) ทุกครั้งที่เรียก `/api/auth/refresh` โทเค็นเดิมจะถูกตั้งค่า `IsRevoked = true` แบบ Atomic แล้วออกโทเค็นคู่ใหม่แทน (**Rotation**)

```mermaid
sequenceDiagram
    participant B as เบราว์เซอร์
    participant AE as AuthEndpoints
    participant AS as AuthService
    participant DB as identity."RefreshTokens"

    B->>AE: POST /api/auth/refresh (HttpOnly cookie)
    AE->>AS: RefreshAsync(rawToken)
    AS->>AS: hash = SHA256(rawToken)
    AS->>DB: UPDATE SET IsRevoked=true\nWHERE TokenHash=hash AND !IsRevoked AND ExpiresAt>now
    alt อัปเดตได้ 0 แถว (ถูกใช้แล้ว/หมดอายุ)
        DB-->>AS: 0 rows
        AS-->>AE: null
        AE-->>B: 401 INVALID_REFRESH_TOKEN
    else อัปเดตได้ 1 แถว
        DB-->>AS: User
        AS->>DB: INSERT RefreshToken ใหม่ (SHA-256)
        AS-->>AE: Access + Refresh Token คู่ใหม่
        AE-->>B: 200 OK + Set-Cookie: refreshToken (HttpOnly, SameSite=Strict)
    end
```

## การทำงานในโปรเจกต์นี้

[AuthRepository.cs · L49–61](../../../backend/Modules/LeaveManagement.Identity/AuthRepository.cs#L49-L61)

```csharp
    public async Task<User?> UseRefreshTokenAsync(string tokenHash, DateTime now, CancellationToken cancellationToken)
    {
        var revoked = await dbContext.RefreshTokens
            .Where(token => token.TokenHash == tokenHash && !token.IsRevoked && token.ExpiresAt > now)
            .ExecuteUpdateAsync(set => set.SetProperty(token => token.IsRevoked, true), cancellationToken);

        return revoked == 0
            ? null
            : await dbContext.RefreshTokens
                .Where(token => token.TokenHash == tokenHash)
                .Select(token => token.User)
                .SingleAsync(cancellationToken);
    }
```

เนื่องจาก `ExecuteUpdateAsync` รันคำสั่ง SQL `UPDATE ... WHERE "TokenHash" = ... AND NOT "IsRevoked" AND "ExpiresAt" > now` แบบ Atomic ภายใน `TransactionRunner.RunAsync` หากมีคำขอ Refresh 2 รายการส่งโทเค็นเดียวกันเข้ามาพร้อมกัน จะไม่มีทางผ่านทั้งคู่: PostgreSQL ล็อกแถวนั้น คำขอแรกอัปเดตได้ `revoked == 1` ส่วนคำขอที่สองจะได้ `revoked == 0` และรับ `401 INVALID_REFRESH_TOKEN`

[TokenService.cs · L38–50](../../../backend/Modules/LeaveManagement.Identity/TokenService.cs#L38-L50)

```csharp
    public string CreateRefreshToken()
    {
        return Convert.ToHexString(RandomNumberGenerator.GetBytes(64));
    }

    /// <summary>
    /// A fast hash that an index can find. Slow ones like BCrypt protect passwords, which people choose; nobody can guess
    /// 64 random bytes.
    /// </summary>
    public static string HashRefreshToken(string rawRefreshToken)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawRefreshToken)));
    }
```

เดิมทีระบบเคยแฮช Refresh Token ด้วย BCrypt ทำให้ต้องวนตรวจสอบทีละแถวและใช้เวลาถึง **7.5 วินาที** เมื่อมีผู้ใช้ล็อกอินเพียง 60 คน Migration `AddListIndexesAndFastRefreshTokens` เปลี่ยนมาใช้ SHA-256 พร้อม Unique Index ลดเวลาลงเหลือ **12 มิลลิวินาที** แม้มีผู้ใช้ 5,000 คน โดยยังคงปลอดภัยเพราะโทเค็นสุ่มมีความสุ่มสูงถึง 512 บิต

## จะเกิดอะไรขึ้นเมื่อเกิดข้อผิดพลาด?

- **โทเค็นถูกเพิกถอนหรือหมดอายุ**: `/api/auth/refresh` คืนค่า `401 INVALID_REFRESH_TOKEN` ฝั่ง Frontend จะล้าง `AuthStore` และพาไปหน้า `/auth/login`
- **ข้อจำกัดที่ทราบ (HTTP บน localhost)**: คุกกี้ Refresh Token เป็น `Secure` โดยค่าเริ่มต้นเฉพาะใน Production เพราะ Docker ในเครื่องใช้ HTTP ที่พอร์ต 4200 เมื่ออยู่หลัง HTTPS ให้ตั้ง `COOKIE_SECURE=true`
- **โทเคนที่ถูกขโมย**: ทุกโทเคนมี `FamilyId` ของการเข้าสู่ระบบครั้งที่ออกมา หากโทเคนที่หมุนเวียนไปแล้วเกิน 30 วินาทีถูกนำกลับมาใช้ แสดงว่ามีคนถืออยู่สองคน ระบบจึงเพิกถอนทั้ง Family และบันทึก `RefreshTokenReused` ในประวัติการเข้าสู่ระบบ ภายใน 30 วินาทีจะตอบเพียง `401` เพราะสองแท็บอาจขอพร้อมกัน ส่วน Access Token ที่ออกไปแล้วยังใช้ได้จนหมดอายุ
- **อุปกรณ์ที่เข้าสู่ระบบอยู่**: หนึ่ง Family คือหนึ่งอุปกรณ์ `GET /api/auth/sessions` แสดงรายการ และ `DELETE /api/auth/sessions/{id}` ให้ออกจากระบบทีละเครื่อง Access Token มีรหัสของ Family ใน Claim `sid` และทุกคำขอตรวจว่า Family ยังอยู่ อุปกรณ์จึงออกจากระบบทันทีโดยไม่ต้องรอโทเคนหมดอายุ ส่วน Advisory Lock ของ Family กันไม่ให้การ Refresh ในจังหวะเดียวกันสร้างโทเคนใหม่
- **การล้างข้อมูล**: `IdentityCleanupService` ลบโทเคนที่หมดอายุวันละครั้ง โทเคนที่ถูกเพิกถอนจะอยู่จนหมดอายุ เพราะใช้ตรวจจับการใช้ซ้ำ
- **รีโหลดหน้าเว็บ**: `AuthStore` เก็บ Access Token ในหน่วยความจำเท่านั้น หลังรีโหลด Route Guard `signedIn` จะเรียก `/api/auth/refresh` หนึ่งครั้ง ผู้ใช้จึงยังอยู่ในระบบตราบเท่าที่คุกกี้ยังใช้ได้

## วิธีตรวจสอบ

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~AuthEndpointTests"
```

ผลลัพธ์ที่คาดหวัง: เทสต์การหมุนเวียนโทเค็น การจัดการคุกกี้ การเพิกถอนตอนล็อกเอาต์ และการปฏิเสธโทเค็นไม่ถูกต้องผ่านทั้งหมด

หัวข้อที่เกี่ยวข้อง · [Auth Interceptor และการแชร์คำขอ Refresh](auth-interceptor-and-refresh-sharing.md) · [ดัชนีและแผนการคิวรี](indexes-and-query-plans.md)

---

ก่อนหน้า · [JWT และการกำหนดสิทธิ์ตามบทบาท](jwt-and-role-authorization.md) · ถัดไป · [วงจรชีวิตใบลา](leave-request-lifecycle.md)
