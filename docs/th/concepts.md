# คู่มือฉบับเดินเรื่องและสารบัญแนวคิด (Guided Walkthrough & Concept Index)

[กลับไปหน้า README (ภาษาไทย)](../../README.th.md) · [English Version](../concepts.md)

คู่มือนี้เล่าเรื่องราวการทำงานจริงของเพื่อนร่วมงานสมมติ 3 คน — **สุดา** (Employee), **สมชาย** (Manager) และ **นิดา** (HRAdmin) — ตั้งแต่สมัครสมาชิกจนถึงการอนุมัติใบลาและรับแจ้งเตือนสด เพื่ออธิบายว่าแต่ละคลิกทำงานผ่าน Angular 22, Nginx, ASP.NET Core 10, PostgreSQL 16, Kafka 3.9 และ Redis 8 อย่างไร อะไรที่อาจล้มเหลวได้ และโค้ดจริงอยู่ที่ไหน

---

## ภาพรวมสถาปัตยกรรม

![ภาพรวมสถาปัตยกรรมระบบ](../images/system-architecture-visual.jpg)

*แผนภาพเวกเตอร์แบบละเอียด:* [System Overview SVG](../architecture/system-overview.svg) · [Backend Modular Monolith SVG](../architecture/backend-architecture.svg) · [Frontend Angular 22 SVG](../architecture/frontend-architecture.svg) · [PostgreSQL 4-Schema ERD SVG](../architecture/database-erd.svg)

ทุกคำขอจากผู้ใช้เข้าผ่าน **Nginx 1.29** (`:4200`) ซึ่งเสิร์ฟแอป Angular 22 บังคับใช้ Rate Limit ต่อ IP และกระจายโหลด `/api`, `/hubs`, `/openapi` ไปยัง **ASP.NET Core 10** แบบ Stateless 2 Replica ภายในแต่ละตัวแบ่งออกเป็น 5 โมดูล (`Identity`, `Leave`, `Notifications`, `Admin`, `Shared`) ที่ใช้ PostgreSQL 16 ร่วมกันโดยแยกเป็น 4 Schema (`identity`, `leave`, `notifications`, `messaging`)

- อ่านเพิ่มเติม: [Modular Monolith](concepts/modular-monolith.md) · [ขอบเขตและสัญญาของโมดูล](concepts/module-contracts-and-boundaries.md) · [ความเป็นเจ้าของ Schema และ Migrations](concepts/schema-ownership-and-migrations.md) · [Nginx Reverse Proxy และการจำกัดอัตราคำขอ](concepts/nginx-proxy-and-rate-limiting.md) · [Docker Compose และ Multi-Stage Builds](concepts/docker-compose-and-multi-stage-builds.md)

---

## ขั้นตอนที่ 1: การสมัครสมาชิกและเข้าสู่ระบบ

1. **สมชาย** สมัครเป็น `Manager` ผ่าน `/auth/register` (`POST /api/auth/register`) ตัว `AuthService` แฮชรหัสผ่านด้วย **BCrypt**, บันทึก `identity."Users"`, แจ้งโมดูล `Leave` ผ่าน `INewUserHandler` ให้สร้าง `leave."ManagerProfiles"` ใน Transaction เดียวกัน แล้วออก HS256 JWT (อายุ 60 นาที) พร้อม Refresh Token สุ่ม 64 ไบต์ที่เก็บค่าแฮช **SHA-256** ใน `identity."RefreshTokens"` และส่งกลับในคุกกี้ `HttpOnly`, `SameSite=Strict`
2. **สุดา** สมัครเป็น `Employee` โดยระบุ `managerUsername: "somchai"` ระบบตรวจว่ามีผู้จัดการชื่อนี้จริง และสร้าง `leave."EmployeeProfiles"` ให้สุดาพร้อมวันลาพักร้อน **10 วัน** และลาป่วย **5 วัน**
3. บนเบราว์เซอร์ `AuthStore` เก็บ JWT ไว้ในหน่วยความจำ Directive `[appRoleVisible]` เปิดเมนู **My Leave** และ `NotificationStore` เชื่อมต่อ WebSocket ตรง (`skipNegotiation: true`) ไปที่ `/hubs/notifications?access_token=...`
4. หาก Access Token ของสุดาหมดอายุระหว่างที่หน้าจอยิง API 2 เส้นพร้อมกัน `authInterceptor` จะดัก `401` แล้วแชร์คำขอ `AuthStore.refresh()` เพียง **1 ครั้ง** เพื่อให้ Refresh Token ที่ใช้ได้ครั้งเดียวหมุนเวียนได้อย่างราบรื่น

- อ่านเพิ่มเติม: [การแฮชรหัสผ่านและการสมัครสมาชิก](concepts/password-hashing-and-registration.md) · [JWT และการกำหนดสิทธิ์ตามบทบาท](concepts/jwt-and-role-authorization.md) · [การหมุนเวียน Refresh Token](concepts/refresh-token-rotation.md) · [โครงสร้างผลลัพธ์ API และการจัดการข้อผิดพลาด](concepts/api-envelope-and-error-handling.md) · [Angular Signals Stores](concepts/angular-signals-stores.md) · [Auth Interceptor และการแชร์คำขอ Refresh](concepts/auth-interceptor-and-refresh-sharing.md) · [การแสดงผลตามบทบาทและเส้นทาง](concepts/role-visibility-and-routing.md)

---

## ขั้นตอนที่ 2: การยื่นและแก้ไขใบลา

![วงจรชีวิตใบลาและโควตาทีม](../images/leave-lifecycle-visual.jpg)

1. สุดาเปิดหน้า `/employee/leave` ตัว `TeamStore.loadAvailability()` เรียก `GET /api/leave-availability` สำหรับ 365 วันข้างหน้า แสดงวันลาคงเหลือ (`10 annual, 5 sick`) และปิดวันที่ทีมเต็มเป็นสีเทาบนปฏิทิน
2. สุดายื่นลาพักร้อน 3 วัน (`POST /api/leave-requests`) ภายใน `TransactionRunner.RunAsync` ระบบล็อก `EmployeeProfile` ของสุดา ตรวจ `IdempotencyKey` (SHA-256) และวันลาซ้อนทับ ตรวจโควตาทีม หักวันลาทันที (`10 → 7`) บันทึกใบลาสถานะ `Pending` พร้อม `ExpiresAt = now + 30d` บันทึก `ActivityLog` และวาง `LeaveEvent (Requested)` ลง `messaging."OutboxEvents"`
3. หากสุดากด Submit ซ้ำ `LeaveRequestStore.submitting()` จะกันไว้ฝั่ง UI และ Partial Unique Index บน `IdempotencyKey` รับประกันว่ามีใบลา Active ได้ไม่เกิน 1 ใบ (`409 DUPLICATE_REQUEST`)
4. ก่อนสมชายตัดสินใจ สุดาสามารถแก้ไขใบลา (`PUT /api/leave-requests/{id}`) โดยส่ง `version` (`xmin`) กลับไป หรือยกเลิกผ่าน API (`PATCH /api/leave-requests/{id}/cancel` เพื่อคืนวันลา 3 วัน)

- อ่านเพิ่มเติม: [วงจรชีวิตใบลา](concepts/leave-request-lifecycle.md) · [Idempotency และการป้องกันวันลาซ้อนทับ](concepts/idempotency-and-overlap-protection.md) · [Optimistic UI และการกรองปฏิทิน](concepts/optimistic-ui-and-date-filtering.md)

---

## ขั้นตอนที่ 3: โควตาการลาของทีมและการทำงานพร้อมกัน

![การควบคุมการทำงานพร้อมกันและ Outbox Pipeline](../images/concurrency-outbox-visual.jpg)

1. สมชายตั้งโควตาทีมไว้ที่ `MaxAwayPerDay = 2` (`PUT /api/team/leave-limit`)
2. เมื่อสุดาและเพื่อนร่วมทีมอีก 2 คนยื่นลาพักร้อนในวันอังคารเดียวกันพร้อมกันในเสี้ยววินาที ทุกคำขอจะล็อกตาม **ลำดับเดียวกันทั้งระบบ**: `EmployeeProfiles` → `ManagerProfiles` → `LeaveRequests` ทำให้มีเพียงทีละ Transaction ที่นับจำนวนเพื่อนร่วมทีม (`TeamCalendar.FirstFullDay`) และจองสิทธิ์ คนที่ 3 จะได้รับ `409 TEAM_DAY_FULL` พร้อมวันที่เต็ม
3. การลาป่วย (`Sick`) และประเภทที่ HR ตั้งว่าไม่นับโควตา ข้าม `LockTeamAsync` และไม่กินโควตาทีม
4. หาก PostgreSQL ยุติ Transaction จาก Deadlock (`40P01`) ตัว `TransactionRunner` จะล้าง `ChangeTracker`, เพิ่มเมตริก `leave.transaction.retries` และลองรันซ้ำสูงสุด 3 ครั้ง

- อ่านเพิ่มเติม: [โควตาการลาพร้อมกันของทีม](concepts/team-leave-limit.md) · [Pessimistic Locking และการป้องกัน Deadlock](concepts/pessimistic-locking-and-deadlocks.md)

---

## ขั้นตอนที่ 4: การพิจารณาของผู้จัดการและการตรวจเวอร์ชัน

1. สมชายเปิด `/manager/requests` (`GET /api/leave-requests?status=Pending`) และเห็นใบลาของสุดา (`version = 42`)
2. เมื่อสมชายกด **Approve** ตัว `LeaveRequestStore.approveOptimistic` จะเอาแถวนั้นออกจากตารางทันทีและยิง `PATCH /api/leave-requests/{id}/approve?version=42`
3. หากสุดาเพิ่งแก้ไขวันลาไป 1 วินาทีก่อนหน้า (ทำให้ `xmin` ใน PostgreSQL ขยับเป็น `43`) `LeaveRequestService` จะปฏิเสธด้วย `409 CONCURRENT_MODIFICATION` และฝั่ง Angular จะคืนแถวนั้นกลับเข้าตารางพร้อมข้อความ `"Please refresh and retry"`
4. หากสมชายกด **Reject** หน้าต่าง `RejectDialogComponent` จะรับเหตุผลความยาว 10–1000 ตัวอักษร ฝั่ง Backend คืนวันลา 3 วันให้สุดา บันทึก `LeaveRejected` ลง `ActivityLogs` และเพิ่มอีเวนต์ `Rejected` ลง `OutboxEvents`

- อ่านเพิ่มเติม: [Optimistic Concurrency ด้วย xmin](concepts/optimistic-concurrency-xmin.md) · [Optimistic UI และการกรองปฏิทิน](concepts/optimistic-ui-and-date-filtering.md)

---

## ขั้นตอนที่ 5: อีเวนต์แบบอะซิงโครนัสและการแจ้งเตือนสด

*แผนภาพลำดับเหตุการณ์:* [Leave Approval & Live Notification Sequence SVG](../architecture/business-sequence.svg)

1. ทันทีที่การอนุมัติ Commit สำเร็จ `TransactionRunner` จะปลุก `OutboxSignal` ตัว `OutboxPublisher` ขอ Advisory Lock `7201001` (ให้ส่งทีละ Replica) ส่ง `LeaveEvent (Approved)` เข้า Kafka Topic `leave-events` โดยใช้ `EmployeeId` ของสุดาเป็น Key (แนบ W3C `traceparent`) แล้วประทับเวลา `PublishedAt`
2. แม้ Kafka จะล่มอยู่ชั่วคราว การอนุมัติของสมชายก็ยังสำเร็จ — อีเวนต์จะรออย่างปลอดภัยใน `messaging."OutboxEvents"` และส่งตามไปเองเมื่อ Kafka กลับมา
3. `LeaveEventConsumer` (บน Replica ใดก็ได้ในกลุ่ม `leave-notifications`) อ่านอีเวนต์ บันทึกลง `notifications."Notifications"` โดยใช้ `Id = LeaveEvent.Id` พร้อม `ON CONFLICT ("Id") DO NOTHING` เพื่อกันซ้ำ แล้วส่ง `ReceiveNotification` ผ่าน SignalR
4. แม้ WebSocket ของสุดาจะเกาะอยู่กับ API *อีกตัวหนึ่ง* **Redis 8 SignalR Backplane** จะส่งต่อข้อความข้าม Replica ให้กระดิ่งแจ้งเตือนของสุดาอัปเดตสดทันทีโดยไม่ต้องรีเฟรชหน้า
5. หากมีข้อความเสียหายแปลง JSON ไม่ได้ (หรือล้มเหลวครบ 4 ครั้งที่ไม่ใช่ DB ล่ม) `LeaveEventConsumer` จะย้ายไป `leave-events.notifications.dlt` พร้อม Header `error` เพื่อไม่ให้บล็อกการแจ้งเตือนของคนอื่น

- อ่านเพิ่มเติม: [Transactional Outbox](concepts/transactional-outbox.md) · [Kafka Consumer และ Dead-Letter Topic](concepts/kafka-consumer-and-dead-letters.md) · [การแจ้งเตือนแบบ Idempotent](concepts/idempotent-notifications.md) · [SignalR และ Redis Backplane](concepts/signalr-and-redis-backplane.md) · [สัญญาข้อมูล Leave Event](events/leave-events.md)

---

## ขั้นตอนที่ 6: การหมดอายุอัตโนมัติและการตรวจสอบของ HR

1. ทุก 1 ชั่วโมง `LeaveRequestExpiryService` สแกนชุดละไม่เกิน 100 พนักงานที่มีใบลา `Pending` เลย `ExpiresAt` ล็อกโปรไฟล์และใบลาตามลำดับ ID ปรับสถานะเป็น `Expired` คืนวันลา และวางอีเวนต์ `Expired` ลง Outbox
2. **นิดา** (HRAdmin) เปิด `/admin/users` เพื่อดูรายชื่อผู้ใช้ทั้งหมด (`GET /api/admin/users` ผสานข้อมูลจาก `IUserDirectory` และ `IStaffDirectory`) และไล่ดูประวัติกิจกรรม (`GET /api/admin/activity-logs`)
3. ทุกรายการแบบแบ่งหน้า (`/api/leave-requests`, `/api/notifications`, `/api/admin/activity-logs`) ใช้ **Base64Url Cursor Pagination** คู่กับ Composite/Partial Index ทำให้หน้าท้าย ๆ ยังเร็วระดับ ~0.1 ms แม้มีข้อมูล 200,000 แถว

- อ่านเพิ่มเติม: [งานพื้นหลังหมดอายุใบลา](concepts/background-expiry-job.md) · [การแบ่งหน้าด้วย Cursor Pagination](concepts/cursor-pagination.md) · [ดัชนีและแผนการคิวรี](concepts/indexes-and-query-plans.md)

---

## ขั้นตอนที่ 7: การรับมือข้อผิดพลาด, Observability และการตรวจสอบ

- **เมื่อ Replica หนึ่งล่ม**: Nginx ข้ามเครื่องที่ไม่ตอบภายใน `300ms` (`proxy_next_upstream error timeout`), SignalR เชื่อมต่อใหม่อัตโนมัติและโหลดแจ้งเตือนที่ตกหล่น ส่วน Kafka สลับ Partition ภายใน ~10 วินาที
- **การสังเกตการณ์ระบบ**: เปิด `OBSERVABILITY_ENABLED=true` และ `COMPOSE_PROFILES=monitoring` เพื่อส่ง Trace ไป Jaeger (`:16687`), ส่ง OTLP Metrics ไป Prometheus (`:9190`) พร้อม Alert 11 กฎที่ทดสอบได้ด้วย `promtool` และดูแดชบอร์ดบน Grafana (`:3301`)
- **การทดสอบอัตโนมัติ**: `dotnet test LeaveManagement.slnx` รัน xUnit บน Testcontainers PostgreSQL 16 และ Kafka 3.9 จริง ส่วน `cd frontend && npm test` รัน Vitest Unit Tests

- อ่านเพิ่มเติม: [Health Checks และการสลับเครื่องเมื่อล่ม](concepts/health-checks-and-failover.md) · [OpenTelemetry, Prometheus และ Jaeger](concepts/opentelemetry-prometheus-jaeger.md) · [Testcontainers และ Architecture Tests](concepts/testcontainers-and-architecture-tests.md) · [คู่มือปฏิบัติการ Observability และ Alerts](observability/operations-and-alerts.md)

---

## สารบัญแนวคิดทั้งหมด (28 บทความ)

### 1. สถาปัตยกรรมระบบและขอบเขตโมดูล
1. [Modular Monolith](concepts/modular-monolith.md) — ทำไมต้องแยก ASP.NET Core API เดียวออกเป็น 5 โมดูล โดยไม่แยกเป็นหลายเซิร์ฟเวอร์?
2. [ขอบเขตและสัญญาของโมดูล](concepts/module-contracts-and-boundaries.md) — อะไรที่ป้องกันไม่ให้โมดูลหนึ่งแอบเข้าไปอ่านตารางหรือโค้ดภายในของอีกโมดูลหนึ่ง?
3. [โครงสร้างผลลัพธ์ API และการจัดการข้อผิดพลาด](concepts/api-envelope-and-error-handling.md) — ทุก Endpoint ส่งคืน JSON รูปแบบเดียวกันได้อย่างไร แม้ในกรณีที่เกิดข้อผิดพลาดไม่คาดคิด?

### 2. การยืนยันตัวตนและความปลอดภัย
4. [การแฮชรหัสผ่านและการสมัครสมาชิก](concepts/password-hashing-and-registration.md) — ระบบสมัครสมาชิกแฮชรหัสผ่านด้วย BCrypt และสร้างโปรไฟล์พนักงานข้ามโมดูลใน Transaction เดียวได้อย่างไร?
5. [JWT และการกำหนดสิทธิ์ตามบทบาท](concepts/jwt-and-role-authorization.md) — API ตรวจสอบตัวตนผู้เรียกและบังคับใช้สิทธิ์ของ HRAdmin, Manager และ Employee ได้อย่างไร?
6. [การหมุนเวียน Refresh Token](concepts/refresh-token-rotation.md) — ระบบหมุนเวียน Refresh Token อย่างปลอดภัยด้วย SHA-256 และ HttpOnly Cookie ได้อย่างไร?

### 3. โดเมนใบลาและการทำงานพร้อมกัน
7. [วงจรชีวิตใบลา](concepts/leave-request-lifecycle.md) — ใบลาเปลี่ยนสถานะจาก Pending ไปเป็น Approved, Rejected, Cancelled หรือ Expired โดยรักษาความถูกต้องของวันลาคงเหลือได้อย่างไร?
8. [โควตาการลาพร้อมกันของทีม](concepts/team-leave-limit.md) — ผู้จัดการจำกัดจำนวนคนในทีมที่ลาพร้อมกันในวันเดียวกันโดยไม่บล็อกการลาป่วยได้อย่างไร?
9. [Pessimistic Locking และการป้องกัน Deadlock](concepts/pessimistic-locking-and-deadlocks.md) — Row Locks, ลำดับการล็อกแบบเข้มงวด และการ Retry อัตโนมัติช่วยป้องกันการใช้วันลาซ้ำได้อย่างไร?
10. [Optimistic Concurrency ด้วย xmin](concepts/optimistic-concurrency-xmin.md) — PostgreSQL `xmin` ป้องกันไม่ให้ผู้จัดการอนุมัติใบลาที่พนักงานเพิ่งแก้ไขไปได้อย่างไร?
11. [Idempotency และการป้องกันวันลาซ้อนทับ](concepts/idempotency-and-overlap-protection.md) — อะไรที่ป้องกันไม่ให้การกดปุ่มซ้ำหรือเลือกช่วงวันที่ซ้อนกันสร้างใบลาซ้ำซ้อน?
12. [งานพื้นหลังหมดอายุใบลา](concepts/background-expiry-job.md) — `LeaveRequestExpiryService` ทำให้ใบลาค้างเก่าหมดอายุบนหลาย Replica โดยไม่คืนวันลาซ้ำสองครั้งได้อย่างไร?

### 4. ฐานข้อมูลและประสิทธิภาพ
13. [ความเป็นเจ้าของ Schema และ Migrations](concepts/schema-ownership-and-migrations.md) — PostgreSQL ทั้ง 4 Schema ใช้ประวัติ EF Core Migration ร่วมกันและรัน Migration อย่างปลอดภัยบนหลาย Replica ได้อย่างไร?
14. [การแบ่งหน้าด้วย Cursor Pagination](concepts/cursor-pagination.md) — Base64Url Keyset Pagination ช่วยให้หน้าท้าย ๆ เร็วเท่าหน้าแรกและไม่เกิดแถวซ้ำเมื่อมีข้อมูลใหม่ได้อย่างไร?
15. [ดัชนีและแผนการคิวรี](concepts/indexes-and-query-plans.md) — Partial Index และ Composite Index ลดเวลาคิวรีจากหลักวินาทีเหลือระดับมิลลิวินาทีได้อย่างไร?

### 5. อีเวนต์และการแจ้งเตือนเรียลไทม์
16. [Transactional Outbox](concepts/transactional-outbox.md) — การอนุมัติใบลายังทำงานสำเร็จขณะ Kafka ล่ม และส่งอีเวนต์ตามลำดับเมื่อ Kafka กลับมาได้อย่างไร?
17. [Kafka Consumer และ Dead-Letter Topic](concepts/kafka-consumer-and-dead-letters.md) — `LeaveEventConsumer` ลองทำซ้ำเมื่อเกิดปัญหาชั่วคราว และแยกข้อความเสียไปไว้ Dead-Letter Topic ได้อย่างไร?
18. [การแจ้งเตือนแบบ Idempotent](concepts/idempotent-notifications.md) — อะไรที่ป้องกันไม่ให้อีเวนต์ที่ Kafka ส่งซ้ำสร้างการแจ้งเตือนเบิ้ลให้พนักงาน?
19. [SignalR และ Redis Backplane](concepts/signalr-and-redis-backplane.md) — การแจ้งเตือนแบบเรียลไทม์ส่งไปถึงพนักงานที่เชื่อมต่ออยู่กับ API Replica อีกตัวหนึ่งได้อย่างไร?

### 6. Frontend (Angular 22)
20. [Angular Signals Stores](concepts/angular-signals-stores.md) — Signal Store ของ Angular 22 จัดการเซสชัน ใบลา โควตาทีม และการแจ้งเตือนอย่างไร?
21. [Auth Interceptor และการแชร์คำขอ Refresh](concepts/auth-interceptor-and-refresh-sharing.md) — HTTP Interceptor ลองส่งคำขอที่ได้ `401` ใหม่โดยแชร์การ Refresh Token เพียงครั้งเดียวได้อย่างไร?
22. [การแสดงผลตามบทบาทและเส้นทาง](concepts/role-visibility-and-routing.md) — UI ปรับเมนูตามบทบาทของผู้ใช้โดยยังคงพึ่งพา API เป็นผู้บังคับใช้สิทธิ์หลักได้อย่างไร?
23. [Optimistic UI และการกรองปฏิทิน](concepts/optimistic-ui-and-date-filtering.md) — Frontend ปิดวันที่โควตาทีมเต็มบนปฏิทิน และย้อนกลับรายการอนุมัติเมื่อเซิร์ฟเวอร์ปฏิเสธได้อย่างไร?

### 7. โครงสร้างพื้นฐานและ Reverse Proxy
24. [Nginx Reverse Proxy และการจำกัดอัตราคำขอ](concepts/nginx-proxy-and-rate-limiting.md) — Nginx ทำหน้าที่เสิร์ฟ Angular SPA, กระจายโหลด API, ส่งต่อ WebSocket และจำกัดอัตราคำขอได้อย่างไร?
25. [Docker Compose และ Multi-Stage Builds](concepts/docker-compose-and-multi-stage-builds.md) — Multi-Stage Dockerfile และ Compose Profiles ช่วยรันทั้งระบบโดยไม่ต้องเปิดพอร์ต API บนโฮสต์ได้อย่างไร?
26. [Health Checks และการสลับเครื่องเมื่อล่ม](concepts/health-checks-and-failover.md) — `/health`, `/health/live`, `/health/ready` และ `proxy_next_upstream` ของ Nginx รับมือเมื่อ Replica หนึ่งล่มได้อย่างไร?

### 8. การสังเกตการณ์และการทดสอบ
27. [OpenTelemetry, Prometheus และ Jaeger](concepts/opentelemetry-prometheus-jaeger.md) — OpenTelemetry, Prometheus Alerts, Grafana และ Jaeger แกะรอยคำขอตั้งแต่ HTTP ผ่าน Kafka จนถึง SignalR ได้อย่างไร?
28. [Testcontainers และ Architecture Tests](concepts/testcontainers-and-architecture-tests.md) — xUnit, Testcontainers (PostgreSQL + Kafka), Vitest และ `ModuleBoundaryTests` พิสูจน์การทำงานพร้อมกันและขอบเขตโมดูลได้อย่างไร?
