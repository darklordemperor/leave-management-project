# ระบบจัดการการลาพนักงาน (Employee Leave Management System)

🌐 **ภาษา:** ภาษาไทย | [English](README.md)

ระบบจัดการการลาพนักงานแบบ Full-stack สำหรับการยื่น พิจารณา และติดตามใบลาของพนักงาน

## ภาพรวมโปรเจกต์

ระบบรองรับ 3 บทบาทหลัก:

- **HRAdmin** ดูใบลาทั้งหมดในองค์กร รายชื่อผู้ใช้ และประวัติกิจกรรมผ่านหน้าผู้ดูแลระบบ
- **Manager** ดูใบลาของพนักงานในทีม อนุมัติหรือปฏิเสธพร้อมระบุเหตุผล และกำหนดโควตาการลาพร้อมกันของทีมได้
- **Employee** สมัครสมาชิก ยื่นใบลา แก้ไข/ยกเลิกใบลาที่รอพิจารณา และรับการแจ้งเตือนแบบเรียลไทม์เมื่อใบลาถูกอนุมัติ ปฏิเสธ หรือหมดอายุ

ขั้นตอนการทำงานหลัก:

```text
พนักงานยื่นใบลา -> ผู้จัดการอนุมัติ/ปฏิเสธ -> พนักงานรับการแจ้งเตือนสด
```

## เทคโนโลยีที่ใช้ (Tech Stack)

| ส่วนประกอบ | เทคโนโลยี | เวอร์ชัน |
| --- | --- | --- |
| Backend Runtime | .NET SDK / ASP.NET Core | 10.0 LTS |
| ภาษาฝั่ง Backend | C# | 14 |
| ORM | EF Core | 10.0 |
| ไดรเวอร์ PostgreSQL | Npgsql.EntityFrameworkCore.PostgreSQL | 10.x |
| เอกสาร API | Microsoft.AspNetCore.OpenApi | 10.0 built-in OpenAPI |
| การยืนยันตัวตน | JWT Access Token + Refresh Token | ASP.NET Core Authentication |
| เรียลไทม์ | ASP.NET Core SignalR | 10.0 |
| Health Checks | ASP.NET Core Health Checks, NpgSql, UI.Client | 9.0.0 |
| การแฮชรหัสผ่าน | BCrypt.Net-Next | 4.2.0 |
| Frontend | Angular | 22 (Standalone Components) |
| UI Library | Angular Material / CDK | 22 |
| การจัดการ State | Angular Signals | 22 |
| SignalR Client | `@microsoft/signalr` | 10.x |
| การทดสอบ Frontend | Vitest + jsdom | 4.x |
| Node.js | Node.js | `node:26-alpine` (ตอน Build) |
| ฐานข้อมูล | PostgreSQL | 16-alpine |
| ระบบอีเวนต์ | Apache Kafka, Confluent.Kafka | 3.9, 2.16 |
| Reverse Proxy / Load Balancer | Nginx | `nginx:1.29-alpine` |
| SignalR Backplane | Redis | `redis:8-alpine` |
| Observability | OpenTelemetry, Prometheus, Grafana, Jaeger | 1.22, 3.2, 11.5, 2.20 |
| คอนเทนเนอร์ | Docker Compose | รองรับ Docker Desktop ล่าสุด |

## สถาปัตยกรรมระบบ

![ภาพรวมสถาปัตยกรรมระบบ](docs/images/system-architecture-visual.jpg)

*แผนภาพสถาปัตยกรรมแบบเวกเตอร์:* [System Overview](docs/architecture/system-overview.svg) · [Backend Modular Monolith](docs/architecture/backend-architecture.svg) · [Frontend Angular 22](docs/architecture/frontend-architecture.svg) · [Database 4-Schema ERD](docs/architecture/database-erd.svg) · [Leave Approval Sequence](docs/architecture/business-sequence.svg)

```text
Browser
  |
  v
Nginx: แอป Angular 22, Rate Limits, Load Balancer
  |
  | /api, /hubs, /openapi (HTTP Bearer JWT)
  v
ASP.NET Core 10 Web API (2 Replica) <--Redis--> ส่งต่อการแจ้งเตือนสดข้ามเครื่อง
  |
  | EF Core 10 / Npgsql
  v
PostgreSQL 16 --outbox--> Kafka --> บันทึกแจ้งเตือน + SignalR (ใน API เดียวกัน)
```

ฝั่ง Backend ออกแบบเป็น **Modular Monolith** (โปรแกรมเดียว ฐานข้อมูลเดียว แต่แยกโมดูลขาดจากกัน):

| โมดูล | ข้อมูลที่เป็นเจ้าของ | Schema | โมดูลที่เรียกใช้ได้ |
| --- | --- | --- | --- |
| `Identity` | ผู้ใช้, รหัสผ่าน, โทเค็น | `identity` | - |
| `Leave` | ใบลา, วันลาคงเหลือ, โปรไฟล์พนักงาน/ผู้จัดการ, Activity Log, งานหมดอายุ | `leave` | `Identity` |
| `Notifications` | การแจ้งเตือน, SignalR Hub, Kafka Consumer | `notifications` | `Leave` (เฉพาะ `LeaveEvent`) |
| `Admin` | ไม่มีตารางของตัวเอง: รวมข้อมูลจาก `Identity` และ `Leave` | - | `Identity`, `Leave` |
| `Shared` | Transaction, Outbox, ApiResults (ไม่มี Business Rules) | `messaging` | - |

## เริ่มต้นใช้งาน (Getting Started)

### สิ่งที่ต้องมี

- Docker Desktop
- Node.js รุ่นที่รองรับ Angular CLI 22 (เฉพาะเมื่อรัน Frontend นอก Docker)
- .NET SDK 10 (เฉพาะเมื่อรัน Backend หรือชุดทดสอบนอก Docker)

### การรันด้วย Docker

```bash
cp .env.example .env
docker compose up --build
```

ในสภาพแวดล้อม `Development` และ `Docker` ระบบจะรัน EF Core Migrations อัตโนมัติตอนสตาร์ต (แบบเรียงคิวทีละ Replica) ทุกคำขอเข้าผ่าน Nginx ที่ `FRONTEND_PORT` (ค่าเริ่มต้น `4200`) โดย API ไม่เปิดพอร์ตออกโฮสต์โดยตรง

### การรันชุดทดสอบ

```bash
dotnet test LeaveManagement.slnx
```

```bash
cd frontend && npm test
```

### URLs หลัก

| บริการ | URL |
| --- | --- |
| Frontend | `http://localhost:4200` |
| API | `http://localhost:4200/api` |
| OpenAPI JSON | `http://localhost:4200/openapi/v1.json` |
| Health (ภายใน Docker เท่านั้น) | `docker compose exec backend curl -s http://localhost:8080/health` |

### บัญชีเริ่มต้น

| บทบาท | Username | Password |
| --- | --- | --- |
| HRAdmin | `hradmin` | `Admin@123` |

## ขั้นตอนการสมัครสมาชิก

ผู้ใช้สมัครผ่าน `/api/auth/register` หรือหน้าสมัครสมาชิกบน Angular:
- `role` ต้องเป็น `Manager` หรือ `Employee` เท่านั้น (`HRAdmin` สมัครเองไม่ได้)
- `registerKey` ยอมรับข้อความที่ไม่ว่างใด ๆ (กลไกเริ่มต้น ควรเปลี่ยนเป็นระบบเชิญหรืออนุมัติก่อนขึ้น Production)
- `managerUsername` เป็นทางเลือกสำหรับพนักงานเพื่อผูกกับผู้จัดการที่มีอยู่แล้ว
- พนักงานใหม่เริ่มต้นด้วยวันลาพักร้อน 10 วัน และลาป่วย 5 วัน (`Personal` ไม่หักวันลา)

## สถานะของใบลา (State Machine)

![วงจรชีวิตใบลาและโควตาทีม](docs/images/leave-lifecycle-visual.jpg)

```text
[Pending] --approve--> [Approved]
[Pending] --reject---> [Rejected]
[Pending] --cancel---> [Cancelled]
[Pending] --expired--> [Expired]  <- งานพื้นหลัง (LEAVE_REQUEST_EXPIRE_DAYS ค่าเริ่มต้น 30 วัน)
```

เฉพาะใบลาสถานะ `Pending` เท่านั้นที่เปลี่ยนสถานะได้ ส่วน `Approved`, `Rejected`, `Cancelled` และ `Expired` เป็นสถานะสิ้นสุด

## โควตาการลาพร้อมกันของทีม

ผู้จัดการสามารถกำหนดจำนวนคนสูงสุดในทีมที่ลาพร้อมกันในวันเดียวกัน (`MaxAwayPerDay`) หากไม่กำหนดจะไม่จำกัด:
- ใบลานับโควตาทันทีที่ยื่น (`Pending`) และคืนโควตาเมื่อถูกปฏิเสธ ยกเลิก หรือหมดอายุ
- วันที่เต็มจะตอบกลับ `409 TEAM_DAY_FULL` พร้อมวันที่เต็ม และหน้าปฏิทินจะปิดวันเต็มใน 1 ปีข้างหน้าเป็นสีเทา
- การลาป่วย (`Sick`) ไม่ถูกจำกัดและไม่กินโควตาทีม
- วันเสาร์-อาทิตย์ไม่มีวันเต็ม นับเฉพาะวันจันทร์ถึงวันศุกร์ เช่นเดียวกับการหักวันลา

## งานพื้นหลัง (Background Services)

`LeaveRequestExpiryService` ทำงานทุก 1 ชั่วโมงด้วย `PeriodicTimer` เพื่อปรับใบลา `Pending` ที่เลย `ExpiresAt` เป็น `Expired` คืนวันลา และส่งอีเวนต์ `Expired` ลง Outbox เพื่อแจ้งเตือนพนักงาน

## การจัดการการทำงานพร้อมกัน (Concurrency)

![การควบคุมการทำงานพร้อมกันและ Outbox Pipeline](docs/images/concurrency-outbox-visual.jpg)

- **Row Locks และลำดับการล็อก**: ล็อก `EmployeeProfiles` → `ManagerProfiles` → `LeaveRequests` ตามลำดับเสมอ เพื่อกันการใช้วันลาซ้ำและลดโอกาส Deadlock
- **Retry อัตโนมัติ**: หากเกิด Deadlock `TransactionRunner` ล้าง `ChangeTracker` และลองรันซ้ำอัตโนมัติสูงสุด 3 ครั้ง
- **Optimistic Versioning (`xmin`)**: ส่ง `version` กลับตอนแก้ไขหรืออนุมัติ/ปฏิเสธ หากมีการเปลี่ยนแปลงตัดหน้าจะได้ `409 CONCURRENT_MODIFICATION`
- **แนวป้องกันระดับฐานข้อมูล**: `CHECK` Constraint ห้ามวันลาติดลบ และ Partial Unique Index กันคำขอซ้ำสำหรับใบลาที่ยัง Active

## ระบบอีเวนต์ (Events)

ทุกการเปลี่ยนแปลงใบลาจะบันทึก `LeaveEvent` ลง `messaging."OutboxEvents"` ใน Transaction เดียวกัน จากนั้น `OutboxPublisher` ส่งเข้า Kafka Topic `leave-events` และ `LeaveEventConsumer` บันทึกแจ้งเตือนลง PostgreSQL แบบกันซ้ำด้วย `ON CONFLICT ("Id") DO NOTHING` แล้วส่งผ่าน SignalR (และ Redis Backplane) ไปยังเบราว์เซอร์ ดูรายละเอียดเต็มได้ที่ [สัญญาข้อมูล Leave Event](docs/th/events/leave-events.md)

## การทำงานหลาย Backend พร้อมกัน

Docker Compose รัน API 2 Replica หลัง Nginx (`BACKEND_REPLICAS`) พร้อม Failover ใน `300ms`, Redis SignalR Backplane สำหรับแจ้งเตือนสดข้ามเครื่อง, Advisory Lock สำหรับ Outbox/Migration และ Rate Limit ที่ Nginx

## แผนการคิวรีและดัชนี (Query Plans)

ทดสอบบนฐานข้อมูลจำลอง 200,000 แถวด้วย `scripts/query-plans/seed.sql` และ `explain.sql` (ผลวัดก่อนและหลัง `AddListIndexesAndFastRefreshTokens`):

| รายการ | ก่อนปรับปรุง | หลังปรับปรุง |
| --- | --- | --- |
| Refresh Token | 7.5 s (60 คน, BCrypt) | 12 ms (5,000 คน, SHA-256 + Index) |
| ใบลาทั้งหมดสำหรับ HR | 0.8 s, 75 MB | 6 ms, 8 kB ต่อหน้า |
| Activity Log | 1.2 s, 55 MB | 6 ms, 6 kB ต่อหน้า |
| หน้าท้าย ๆ ของใบลาทั้งหมด | 23 ms (อ่านทั้งตาราง) | 0.1 ms (Index) |
| ใบลารออนุมัติของทีม | 11 ms | 3.4 ms (Index) |
| ใบลาหมดอายุสำหรับงานรายชั่วโมง | 10 ms | 0.1 ms (Index) |

## การสังเกตการณ์ระบบ (Observability)

เปิดใช้งานโดยตั้ง `OBSERVABILITY_ENABLED=true` และ `COMPOSE_PROFILES=monitoring` ใน `.env`:
- **Grafana**: `http://localhost:3301`
- **Prometheus & Alerts (11 กฎ)**: `http://localhost:9190/alerts`
- **Jaeger**: `http://localhost:16687`

ดูคู่มือเต็มได้ที่ [คู่มือปฏิบัติการ Observability และ Alerts](docs/th/observability/operations-and-alerts.md)

## Health Check Endpoints

| Endpoint | วัตถุประสงค์ | สิ่งที่ตรวจ |
| --- | --- | --- |
| `GET /health` | ตรวจสุขภาพเต็มรูปแบบ (Docker ใช้) | App + PostgreSQL |
| `GET /health/live` | Liveness | โปรเซส App เท่านั้น |
| `GET /health/ready` | Readiness | รายการแท็ก `ready` (PostgreSQL) |

## รายการ API Endpoints

คำตอบทั้งหมดใช้รูปแบบ `{ success, data, message, code }` และรายการแบบแบ่งหน้าใช้ `{ items, nextCursor }` (ค่าเริ่มต้น `limit=20`, สูงสุด `100`):

| Method | Path | ผู้มีสิทธิ์ | หน้าที่ |
| --- | --- | --- | --- |
| POST | `/api/auth/register` | ทุกคน | สมัคร Manager หรือ Employee และรับโทเค็น |
| POST | `/api/auth/login` | ทุกคน | เข้าสู่ระบบและรับโทเค็น |
| POST | `/api/auth/refresh` | ผู้มี Refresh Token | หมุนเวียน Refresh Token (จากคุกกี้หรือ Body) |
| POST | `/api/auth/logout` | ผู้มี Refresh Token | เพิกถอน Refresh Token และลบคุกกี้ |
| POST | `/api/leave-requests` | Employee | ยื่นใบลา (ตรวจซ้ำ ซ้อนทับ วันลา และโควตาทีม) |
| GET | `/api/leave-requests` | ทุกบทบาท | ดูรายการใบลาตามสิทธิ์พร้อมตัวกรอง |
| GET | `/api/leave-requests/{id}` | เจ้าของ, ผู้จัดการ, HRAdmin | ดูรายละเอียดใบลา 1 ฉบับ |
| PUT | `/api/leave-requests/{id}` | Employee | แก้ไขใบลา `Pending` ของตน (ต้องส่ง `version`) |
| PATCH | `/api/leave-requests/{id}/cancel` | Employee | ยกเลิกใบลา `Pending` และคืนวันลา |
| PATCH | `/api/leave-requests/{id}/approve` | Manager | อนุมัติใบลาของลูกทีม (ส่ง `?version=` ได้) |
| PATCH | `/api/leave-requests/{id}/reject` | Manager | ปฏิเสธใบลาพร้อมเหตุผล 10–1000 ตัวอักษร |
| GET | `/api/leave-availability?from=&to=` | Employee | ดูวันลาคงเหลือและวันที่ทีมเต็ม |
| GET | `/api/team/leave-limit` | Manager | ดูโควตาการลาพร้อมกันของทีม |
| PUT | `/api/team/leave-limit` | Manager | ตั้งโควตาทีม หรือ `null` เพื่อไม่จำกัด |
| GET | `/api/notifications` | ผู้ล็อกอิน | ดูรายการแจ้งเตือนพร้อม `unreadCount` |
| PATCH | `/api/notifications/{id}/read` | ผู้ล็อกอิน | ทำเครื่องหมายว่าอ่านแล้ว 1 รายการ |
| PATCH | `/api/notifications/read-all` | ผู้ล็อกอิน | ทำเครื่องหมายว่าอ่านแล้วทั้งหมด |
| GET | `/api/admin/users` | HRAdmin | ดูรายชื่อผู้ใช้ทั้งหมดพร้อมโปรไฟล์และผู้จัดการ |
| GET | `/api/admin/activity-logs` | HRAdmin | ดูประวัติกิจกรรมใบลาเรียงจากใหม่สุด |

## คู่มือแนวคิดทางเทคนิคและการเรียนรู้ (Technical Concepts & Learning Guides)

[ติดตามการทำงานจริงในคู่มือฉบับเดินเรื่อง](docs/th/concepts.md) · [สัญญาข้อมูล Leave Event](docs/th/events/leave-events.md) · [คู่มือปฏิบัติการ Observability และ Alerts](docs/th/observability/operations-and-alerts.md)

| หมวดหมู่ | เอกสารแนวคิด |
| --- | --- |
| สถาปัตยกรรมและขอบเขตโมดูล | [Modular Monolith](docs/th/concepts/modular-monolith.md) · [ขอบเขตและสัญญาของโมดูล](docs/th/concepts/module-contracts-and-boundaries.md) · [โครงสร้างผลลัพธ์ API และการจัดการข้อผิดพลาด](docs/th/concepts/api-envelope-and-error-handling.md) |
| การยืนยันตัวตนและความปลอดภัย | [การแฮชรหัสผ่านและการสมัครสมาชิก](docs/th/concepts/password-hashing-and-registration.md) · [JWT และการกำหนดสิทธิ์ตามบทบาท](docs/th/concepts/jwt-and-role-authorization.md) · [การหมุนเวียน Refresh Token](docs/th/concepts/refresh-token-rotation.md) |
| โดเมนใบลาและการทำงานพร้อมกัน | [วงจรชีวิตใบลา](docs/th/concepts/leave-request-lifecycle.md) · [โควตาการลาพร้อมกันของทีม](docs/th/concepts/team-leave-limit.md) · [Pessimistic Locking และการป้องกัน Deadlock](docs/th/concepts/pessimistic-locking-and-deadlocks.md) · [Optimistic Concurrency ด้วย xmin](docs/th/concepts/optimistic-concurrency-xmin.md) · [Idempotency และการป้องกันวันลาซ้อนทับ](docs/th/concepts/idempotency-and-overlap-protection.md) · [งานพื้นหลังหมดอายุใบลา](docs/th/concepts/background-expiry-job.md) |
| ฐานข้อมูลและประสิทธิภาพ | [ความเป็นเจ้าของ Schema และ Migrations](docs/th/concepts/schema-ownership-and-migrations.md) · [การแบ่งหน้าด้วย Cursor Pagination](docs/th/concepts/cursor-pagination.md) · [ดัชนีและแผนการคิวรี](docs/th/concepts/indexes-and-query-plans.md) |
| อีเวนต์และการแจ้งเตือนเรียลไทม์ | [Transactional Outbox](docs/th/concepts/transactional-outbox.md) · [Kafka Consumer และ Dead-Letter Topic](docs/th/concepts/kafka-consumer-and-dead-letters.md) · [การแจ้งเตือนแบบ Idempotent](docs/th/concepts/idempotent-notifications.md) · [SignalR และ Redis Backplane](docs/th/concepts/signalr-and-redis-backplane.md) |
| Frontend (Angular 22) | [Angular Signals Stores](docs/th/concepts/angular-signals-stores.md) · [Auth Interceptor และการแชร์คำขอ Refresh](docs/th/concepts/auth-interceptor-and-refresh-sharing.md) · [การแสดงผลตามบทบาทและเส้นทาง](docs/th/concepts/role-visibility-and-routing.md) · [Optimistic UI และการกรองปฏิทิน](docs/th/concepts/optimistic-ui-and-date-filtering.md) |
| โครงสร้างพื้นฐานและ Proxy | [Nginx Reverse Proxy และการจำกัดอัตราคำขอ](docs/th/concepts/nginx-proxy-and-rate-limiting.md) · [Docker Compose และ Multi-Stage Builds](docs/th/concepts/docker-compose-and-multi-stage-builds.md) · [Health Checks และการสลับเครื่องเมื่อล่ม](docs/th/concepts/health-checks-and-failover.md) |
| การสังเกตการณ์และการทดสอบ | [OpenTelemetry, Prometheus และ Jaeger](docs/th/concepts/opentelemetry-prometheus-jaeger.md) · [Testcontainers และ Architecture Tests](docs/th/concepts/testcontainers-and-architecture-tests.md) |

## ข้อจำกัดที่ทราบ (Known Limitations)

- **HTTP ธรรมดาใน Docker เครื่องพัฒนา**: Nginx ฟังพอร์ต 80 โดยไม่มี TLS และ `AuthEndpoints` ตั้ง `Secure = false` บนคุกกี้ Refresh Token ต้องเพิ่ม HTTPS และตั้ง `Secure = true` ก่อนเปิดใช้งานจริงภายนอก
- **`registerKey` แบบพื้นฐาน**: ยอมรับข้อความที่ไม่ว่างใด ๆ ที่ `/api/auth/register` ควรเปลี่ยนเป็นระบบคำเชิญหรืออนุมัติจาก HR ก่อนขึ้น Production
- **Alert แสดงเฉพาะใน Prometheus**: ยังไม่ได้ตั้งค่า Alertmanager หรือระบบแจ้งเตือนภายนอก และยังไม่มีตัวรวม Log (Loki)
- **ยังไม่มี CI/CD, E2E Browser Test หรือระบบ Backup ฐานข้อมูลอัตโนมัติ**

## แนวทางพัฒนาต่อในอนาคต (Future Improvements)

- เพิ่ม TLS/HTTPS, `real_ip_header` และตั้ง `Secure = true` บนคุกกี้สำหรับสภาพแวดล้อม Production
- เพิ่ม Lazy-loaded Routes ใน Angular
- เพิ่ม Alertmanager, ระบบรวม Log (Loki), CI/CD Pipelines และสคริปต์สำรอง/ทดสอบกู้คืนฐานข้อมูล PostgreSQL
