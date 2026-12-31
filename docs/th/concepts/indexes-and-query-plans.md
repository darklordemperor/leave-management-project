# ดัชนีและแผนการคิวรี (Indexes and Query Plans)

[README](../../../README.th.md#แผนการคิวรีและดัชนี-query-plans) · [คู่มือฉบับเดินเรื่อง](../concepts.md#ขั้นตอนที่-6-การหมดอายุอัตโนมัติและการตรวจสอบของ-hr) · ฐานข้อมูลและประสิทธิภาพ

## Partial Index และ Composite Index ลดเวลาคิวรีจากหลักวินาทีเหลือระดับมิลลิวินาทีได้อย่างไร?

API ที่ดูเร็วเมื่อมีข้อมูลทดสอบแค่ 20 แถว อาจช้าลงอย่างหนักเมื่อบริษัทสะสมใบลา การแจ้งเตือน และประวัติการใช้งานถึง 200,000 แถว การสแกนทั้งตาราง (`Seq Scan`) และการเรียงข้อมูลในหน่วยความจำ (`Sort`) ทำให้กิน CPU สูงและถือ Row Lock นานเกินจำเป็น

ทุกคิวรีหลักในระบบนี้มี **Composite Index** หรือ **Partial Index** รองรับตรงตามลำดับการเรียง และมีการทดสอบแผนคิวรีด้วย `scripts/query-plans/seed.sql` และ `scripts/query-plans/explain.sql` บนข้อมูลจำลอง 200,000 แถว

```mermaid
flowchart LR
    Seed["scripts/query-plans/seed.sql\n(200,000 แถว)"] --> Explain["scripts/query-plans/explain.sql\nEXPLAIN (ANALYZE, BUFFERS)"]
    Explain --> Plans["ตรวจหา Seq Scan, Sort, Buffers"]
    Plans --> Idx["Composite + Partial Indexes\n(LeaveModel, NotificationsModel, MessagingModel)"]
```

## การทำงานในโปรเจกต์นี้

[LeaveModel.cs · L51–64](../../../backend/Modules/LeaveManagement.Leave/LeaveModel.cs#L51-L64)

```csharp
            // Lists of one employee, and of everyone
            entity.HasIndex(request => new { request.EmployeeId, request.CreatedAt, request.Id })
                .IsDescending(false, true, true);
            entity.HasIndex(request => new { request.CreatedAt, request.Id }).IsDescending();
            // Pending requests of a team, and the expiry job. Small, because most requests are decided
            entity.HasIndex(request => new { request.EmployeeId, request.ExpiresAt })
                .HasFilter($"""
                    "Status" = {(int)LeaveRequestStatus.Pending}
                    """);
            // Who is away: read while the team is locked, so it has to be quick. Leaves out the years before
            entity.HasIndex(request => new { request.EmployeeId, request.EndDate })
                .HasFilter($"""
                    "Status" IN ({(int)LeaveRequestStatus.Pending}, {(int)LeaveRequestStatus.Approved})
                    """);
```

Partial Index 2 ตัวช่วยให้คิวรีสำคัญมีขนาดเล็กเสมอแม้เก็บประวัติไว้นานหลายปี:
- `WHERE "Status" = 0` (`Pending`) เก็บดัชนีเฉพาะใบลาที่รอพิจารณา สำหรับคิวของผู้จัดการและงานหมดอายุรายชั่วโมง
- `WHERE "Status" IN (0, 1)` (`Pending`, `Approved`) เก็บดัชนีเฉพาะช่วงเวลาที่ยังมีผลสำหรับ `TeamRepository.ListAwayAsync` ขณะล็อก `ManagerProfile`
- ทำนองเดียวกัน `MessagingModel` สร้าง `IX_OutboxEvents_Unpublished` (`WHERE "PublishedAt" IS NULL`) เพื่อให้ Outbox Publisher อ่านดัชนีที่แทบจะว่างอยู่เสมอ

[explain.sql · L25–33](../../../scripts/query-plans/explain.sql#L25-L33)

```sql
\echo '=== A later page of all requests, for HR'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT * FROM "LeaveRequests" WHERE ("CreatedAt", "Id") < (now() - interval '300 days', :'employee')
ORDER BY "CreatedAt" DESC, "Id" DESC LIMIT 21;

\echo '=== Employees with expired requests, for the hourly job'
EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF)
SELECT DISTINCT "EmployeeId" FROM "LeaveRequests" WHERE "Status" = 0 AND "ExpiresAt" <= now()
ORDER BY "EmployeeId" LIMIT 100;
```

ผลวัดจริงที่บันทึกไว้ใน README (ก่อนและหลัง Migration `AddListIndexesAndFastRefreshTokens` บนข้อมูล 200,000 แถว):
- **หน้าท้าย ๆ ของใบลาทั้งหมด (HR)**: `23 ms` (อ่านทั้งตาราง) → **`0.1 ms`** (Index Seek)
- **ใบลาที่รออนุมัติของทีม**: `11 ms` → **`3.4 ms`**
- **ใบลาที่หมดอายุสำหรับงานรายชั่วโมง**: `10 ms` → **`0.1 ms`**
- **การ Refresh Token**: `7.5 s` (BCrypt ทีละแถว, 60 คน) → **`12 ms`** (SHA-256 Unique Index, 5,000 คน)

## จะเกิดอะไรขึ้นเมื่อเกิดข้อผิดพลาด?

- **คิวรีช้าใน Docker**: `docker-compose.yml` เปิด `log_min_duration_statement=500` และ `log_lock_waits=on` ดังนั้นคิวรีที่ช้ากว่า 500 ms หรือรอล็อกเกิน 1 วินาทีจะปรากฏใน `docker compose logs postgres`
- **เพิ่มตัวกรองใหม่โดยไม่ตรวจแผนคิวรี**: การเพิ่ม `WHERE` หรือ `ORDER BY` ใหม่โดยไม่รัน `scripts/query-plans/` อาจทำให้คิวรีกลับไปทำ `Seq Scan` โดยไม่รู้ตัว

## วิธีตรวจสอบ

รันการทดสอบแผนคิวรีบนฐานข้อมูลชั่วคราว 200,000 แถว:

```bash
docker run -d --rm --name leave-plans -e POSTGRES_PASSWORD=plans -e POSTGRES_DB=plans -p 127.0.0.1:5455:5432 postgres:16-alpine
POSTGRES_PORT=5455 POSTGRES_DB=plans POSTGRES_USER=postgres POSTGRES_PASSWORD=plans dotnet ef database update --project backend/LeaveManagement.API
docker exec -i leave-plans psql -q -U postgres -d plans < scripts/query-plans/seed.sql
docker exec -i leave-plans psql -q -U postgres -d plans < scripts/query-plans/explain.sql
docker stop leave-plans
```

ผลลัพธ์ที่คาดหวัง: แผน `EXPLAIN (ANALYZE, BUFFERS)` ทุกข้อใช้ Index Scan และอ่าน Shared Buffers ต่ำ แทนที่จะเป็น `Seq Scan` + `Sort`

หัวข้อที่เกี่ยวข้อง · [การแบ่งหน้าด้วย Cursor Pagination](cursor-pagination.md) · [การหมุนเวียน Refresh Token](refresh-token-rotation.md)

---

ก่อนหน้า · [การแบ่งหน้าด้วย Cursor Pagination](cursor-pagination.md) · ถัดไป · [Transactional Outbox](transactional-outbox.md)
