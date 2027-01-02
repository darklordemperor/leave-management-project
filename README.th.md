# ระบบจัดการการลาพนักงาน (Employee Leave Management System)

🌐 **ภาษา:** ภาษาไทย | [English](README.md)

ระบบจัดการการลาพนักงานแบบ Full-stack สำหรับการยื่น พิจารณา และติดตามใบลาของพนักงาน แอปรองรับทั้งภาษาไทยและภาษาอังกฤษ

## ภาพรวมโปรเจกต์

ระบบรองรับ 3 บทบาทหลัก:

- **HRAdmin** ดูใบลาทั้งหมดในองค์กร พิจารณาใบลาของผู้ที่ไม่มีผู้จัดการ บันทึกการลาให้ผู้อื่น ดูรายชื่อผู้ใช้ และประวัติกิจกรรมผ่านหน้าผู้ดูแลระบบ
- **Manager** ดูใบลาของพนักงานในทีม อนุมัติหรือปฏิเสธพร้อมระบุเหตุผล และกำหนดโควตาการลาพร้อมกันของทีมได้ ส่วนใบลาของตัวเองส่งให้ HRAdmin
- **Employee** สมัครสมาชิก ยื่นใบลา แก้ไข/ยกเลิกใบลาที่รอพิจารณา ขอยกเลิกใบลาที่อนุมัติแล้ว และรับการแจ้งเตือนแบบเรียลไทม์เมื่อใบลาถูกอนุมัติ ปฏิเสธ หรือหมดอายุ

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
| การทดสอบ Frontend | Vitest + jsdom, Playwright | 4.x, 1.x |
| Node.js | Node.js | `node:26-alpine` (ตอน Build) |
| ฐานข้อมูล | PostgreSQL | 16-alpine |
| ระบบอีเวนต์ | Apache Kafka, Confluent.Kafka | 3.9, 2.16 |
| Reverse Proxy / Load Balancer | Nginx | `nginx:1.30-alpine` |
| SignalR Backplane | Redis | `redis:8-alpine` |
| Observability | OpenTelemetry, Prometheus, Alertmanager, Grafana, Jaeger, Loki | 1.22, 3.2, 0.28, 11.5, 2.20, 3.3 |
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
| `Identity` | ผู้ใช้, รหัสผ่าน, โทเค็น, คีย์สำหรับระบบอื่น | `identity` | - |
| `Leave` | ใบลา, วันลาคงเหลือ, โปรไฟล์พนักงาน/ผู้จัดการ, Activity Log, งานหมดอายุ | `leave` | `Identity` |
| `Notifications` | การแจ้งเตือน, SignalR Hub, Kafka Consumer, อีเมล, ข้อความถึงโทรศัพท์, Webhook | `notifications` | `Leave` (เฉพาะ `LeaveEvent`), `Identity` (เฉพาะการตรวจรหัสผ่านและส่งลิงก์ตั้งรหัสผ่านใหม่) |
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

การทดสอบแบบ End-to-end ต้องมีระบบที่รันอยู่ และติดตั้งเบราว์เซอร์ครั้งแรกครั้งเดียว:

```bash
cd frontend && npx playwright install chromium firefox webkit
```

```bash
cd frontend && npm run e2e
```

GitHub Actions (`.github/workflows/ci.yml`) รันการทดสอบทั้งหมดนี้ทุกครั้งที่ Push และกับทุก Pull Request การทดสอบ E2E รันใน Chromium, Firefox, WebKit (เอนจินของ Safari) และหน้าจอขนาดโทรศัพท์ โดยต้องเพิ่มขีดจำกัดใน `.env` (`LOGIN_RATE_LIMIT=600r/m`, `LOGIN_RATE_BURST=200`, `API_RATE_LIMIT=200r/s`, `API_RATE_BURST=500`)

### URLs หลัก

| บริการ | URL |
| --- | --- |
| Frontend | `http://localhost:4200` |
| API | `http://localhost:4200/api` |
| OpenAPI JSON | `http://localhost:4200/openapi/v1.json` |
| อีเมล (Mailpit เก็บไว้ทั้งหมด) | `http://localhost:8025` |
| Health (ภายใน Docker เท่านั้น) | `docker compose exec backend curl -s http://localhost:8080/health` |

### บัญชีเริ่มต้น

| บทบาท | Username | Password |
| --- | --- | --- |
| HRAdmin | `hradmin` | `Admin@123` |

### การออกเวอร์ชัน (Releases)

Tag เช่น `v1.2.0` เริ่ม `.github/workflows/release.yml` ซึ่งรันการทดสอบทั้งหมด สร้างอิมเมจของ API และ Frontend ตรวจช่องโหว่ร้ายแรงที่มีทางแก้แล้ว ส่งอิมเมจไปที่ `ghcr.io` และสร้าง Release บน GitHub:

```bash
git tag v1.2.0
git push origin v1.2.0
```

บนเซิร์ฟเวอร์ให้ Checkout Tag นั้น ตั้ง `LEAVE_VERSION=1.2.0` ใน `.env` แล้วทำตามคอมเมนต์ใน `docker-compose.prod.yml` แพ็กเกจใหม่บน GitHub เป็นส่วนตัวจนกว่าคุณจะเปลี่ยนในการตั้งค่าของแพ็กเกจ ระหว่างนั้นเซิร์ฟเวอร์ต้องรัน `docker login ghcr.io`

### เข้าสู่ระบบด้วยบัญชีของบริษัท

ผู้ใช้เข้าสู่ระบบด้วย Microsoft Entra ID, Google หรือผู้ให้บริการ OpenID Connect อื่นได้ นอกเหนือจากรหัสผ่าน ให้ลงทะเบียนแอปกับผู้ให้บริการเป็นเว็บแอป ใช้ที่อยู่กลับเป็น `APP_BASE_URL/api/auth/company/callback` แล้วตั้ง `OIDC_AUTHORITY`, `OIDC_CLIENT_ID`, `OIDC_CLIENT_SECRET` และ `OIDC_NAME` (Microsoft: `https://login.microsoftonline.com/<tenant id>/v2.0`, Google: `https://accounts.google.com`)

- HRAdmin ยังเป็นผู้เชิญทุกคน ผู้ใช้สมัครด้วยรหัสผ่านก่อน แล้วเชื่อมต่อบัญชีของบริษัทหนึ่งครั้งในการตั้งค่าบัญชี
- ผู้ให้บริการเป็นผู้ตรวจขั้นที่สอง แอปจึงไม่ถามรหัสยืนยันสองขั้นตอนของตัวเอง
- การตั้งรหัสผ่านใหม่จะยกเลิกการเชื่อมต่อ

### การใช้งานจริง (Production)

- **เริ่มใหม่เอง**: ทุกบริการเริ่มใหม่หลังล่มหรือหลังรีสตาร์ตเซิร์ฟเวอร์ และไม่เริ่ม Mailpit จึงต้องตั้งเซิร์ฟเวอร์อีเมลจริง
- **สิทธิ์น้อยที่สุด**: คอนเทนเนอร์ขอสิทธิ์เพิ่มไม่ได้ มีขีดจำกัดหน่วยความจำและ CPU และ API ทำงานด้วยผู้ใช้ธรรมดา
- **สำรองข้อมูล**: เปิดโปรไฟล์ `backup` เพื่อสำรองแบบเข้ารหัสไปที่อื่น และย้อนกลับไปนาทีใดก็ได้ ดู[คู่มือ](scripts/backup/README.md#automatic-backups)
- **อัปเดต**: Checkout Tag ใหม่แล้วรัน `bash scripts/deploy/update.sh 1.3.0` สคริปต์จะสำรองข้อมูล ปรับฐานข้อมูล แล้วเปลี่ยน API ทีละ Instance หากเวอร์ชันใหม่ไม่เริ่มทำงานจะกลับไปเวอร์ชันเดิมเอง
- **เปลี่ยน `JWT_SECRET`**: ย้ายค่าเดิมไปที่ `JWT_SECRET_PREVIOUS` แล้วตั้งค่าใหม่ ถ้ายังไม่มี `TWO_FACTOR_KEY` ให้ตั้งเป็นค่า**เดิม** เริ่ม API ใหม่ แล้วลบ `JWT_SECRET_PREVIOUS` หลัง `JWT_EXPIRY_MINUTES` หากคีย์เดิมถูกขโมย อย่าตั้ง `JWT_SECRET_PREVIOUS`

## ขั้นตอนการสมัครสมาชิก

ผู้ใช้สมัครผ่าน `/api/auth/register` หรือหน้าสมัครสมาชิกบน Angular:
- `role` ต้องตรงกับคำเชิญ คือ `Manager`, `Employee` หรือ `HRAdmin` โดย HRAdmin คนแรกคือบัญชีเริ่มต้น ซึ่งเชิญคนอื่นต่อได้
- `registerKey` ต้องเป็นรหัสเชิญที่ `HRAdmin` สร้างผ่าน `/api/admin/invitations` ใช้ได้ครั้งเดียว และยังไม่หมดอายุ หากต้องการเชิญหลายคนให้ใช้ไฟล์ CSV ผ่าน `/api/admin/invitations/import` บรรทัดละ `ชื่อ,บทบาท,ชื่อผู้ใช้ของผู้จัดการ` เช่น `Jane Doe,Employee,mina` ระบบตรวจทุกบรรทัดก่อน หากผิดแม้บรรทัดเดียวจะไม่สร้างคำเชิญใดเลย ส่วน HRAdmin ต้องเชิญทีละคน
- `managerUsername` เป็นทางเลือกสำหรับพนักงานเพื่อผูกกับผู้จัดการที่มีอยู่แล้ว
- `department` ต้องอยู่ใน[รายการของ HRAdmin](#แผนกและวันที่ห้ามลา) เมื่อมีรายการแล้ว หน้าสมัครสมาชิกตรวจรหัสเชิญก่อน (`/api/auth/invitation`) แล้วจึงถามข้อมูลที่เหลือ
- `password` ต้องมีอย่างน้อย 8 ตัวอักษรและเดาไม่ง่าย คือไม่ใช่รหัสที่พบบ่อยหรือชื่อผู้ใช้ กฎนี้ใช้กับรหัสผ่านใหม่ทุกครั้ง
- พนักงานและผู้จัดการใหม่เริ่มต้นด้วยจำนวนวันลาตาม[นโยบายการลา](#นโยบายการลา) หรือ[ตามสัดส่วน](#วันลา)หากเข้างานระหว่างปี (`Personal` ไม่หักวันลา) และ HRAdmin เพิ่ม[ประเภทการลา](#ประเภทการลา)ได้ ทั้งแบบมีและไม่มีวันลาคงเหลือ

## สถานะของใบลา (State Machine)

![วงจรชีวิตใบลาและโควตาทีม](docs/images/leave-lifecycle-visual.jpg)

```text
[Pending] --approve--> [Approved]
[Pending] --reject---> [Rejected]
[Pending] --cancel---> [Cancelled]
[Pending] --expired--> [Expired]  <- งานพื้นหลัง (LEAVE_REQUEST_EXPIRE_DAYS ค่าเริ่มต้น 30 วัน)
[Approved] --พนักงานขอ ผู้จัดการตกลง--> [Cancelled]
```

`Rejected`, `Cancelled` และ `Expired` เป็นสถานะสิ้นสุด ส่วนใบลา `Approved` ทำได้เพียงยกเลิก:

- พนักงานขอยกเลิกพร้อมเหตุผลได้จนถึงวันก่อนเริ่มลา (เวลา UTC) ใบลายังคงอนุมัติอยู่จนกว่าผู้จัดการ ผู้รับมอบอำนาจ หรือ HRAdmin (กรณีไม่มีผู้จัดการ) จะตกลง
- เมื่อตกลง ระบบคืนวันลาและที่ว่างของทีม หากไม่ตกลง ใบลาคงเดิมและพนักงานขอใหม่ได้

## เมื่อเปลี่ยนบทบาท

HRAdmin เปลี่ยนพนักงานเป็นผู้จัดการ หรือผู้จัดการเป็นพนักงานได้ (`PATCH /api/admin/users/{id}/role`) โดยวันลาและใบลายังอยู่ครบ

- ผู้จัดการใหม่ไม่มีผู้จัดการอีกต่อไป HRAdmin จึงเป็นผู้พิจารณาใบลา
- ผู้จัดการที่มีทีมต้องมีผู้จัดการคนอื่นที่ยังใช้งานอยู่มารับทีมแทน และการมอบอำนาจของผู้จัดการคนนั้นถูกลบ
- บทบาทใหม่มีผลทันที บทบาท HRAdmin เปลี่ยนเป็นอย่างอื่นไม่ได้ และปิดบัญชี HRAdmin คนสุดท้ายที่ใช้งานอยู่ไม่ได้

## เมื่อพนักงานออกจากงาน

HRAdmin กำหนดวันทำงานวันสุดท้าย (`PATCH /api/admin/users/{id}/last-working-day`) ควรทำทันทีที่ทราบ:

- ใบลาหลังวันนั้นถูกยกเลิก และใบลาที่คร่อมวันนั้นถูกตัดให้สั้นลง ทั้งสองกรณีคืนวันลาและแจ้งเตือนเจ้าของ
- วันลาพักร้อนของปีนั้นคิดตามเดือนจนถึงวันสุดท้าย ปัดขึ้นทีละครึ่งวัน หากใช้เกินแล้ว HRAdmin จะเห็นจำนวนที่เกิน (`annualDaysTooMany`) โดยระบบไม่หักอะไรเพิ่ม
- บัญชีปิดเมื่อวันนั้นสิ้นสุดลง (เวลา UTC) ผู้จัดการระบุคนรับทีมต่อได้ หากไม่ระบุ ทีมจะไม่มีผู้จัดการและ HRAdmin เป็นผู้พิจารณา
- การลบหรือเลื่อนวันจะคำนวณวันลาพักร้อนใหม่ แต่ใบลาที่ยกเลิกไปแล้วไม่กลับมา

หากต้องการปิดการเข้าใช้ทันที HRAdmin ปิดบัญชีผู้ใช้ (`PATCH /api/admin/users/{id}/status`):

- ผู้ใช้เข้าระบบไม่ได้ทันที เพราะทุกคำขอตรวจสถานะบัญชี และ Refresh Token ถูกเพิกถอน
- ใบลาที่รอพิจารณาถูกยกเลิก ส่วนใบลาที่อนุมัติแล้วคงเดิม
- ผู้จัดการที่มีทีมต้องมีผู้จัดการคนอื่นที่ยังใช้งานอยู่มารับทีมแทน และการมอบอำนาจปัจจุบันและในอนาคตของผู้จัดการคนนั้นถูกลบ
- การเปิดบัญชีอีกครั้งไม่คืนสิ่งเหล่านี้

## ลืมรหัสผ่าน

หน้า `/auth/forgot-password` ส่งลิงก์ไปยังอีเมลในการตั้งค่าบัญชี ใช้ได้ครั้งเดียวภายใน 30 นาที และขอได้ 1 ลิงก์ต่อ 2 นาที คำตอบเหมือนกันเสมอเพื่อไม่ให้รู้ว่ามีชื่อผู้ใช้ใดบ้าง ผู้ที่ไม่ได้ตั้งอีเมลให้ติดต่อ HRAdmin การเปลี่ยนอีเมลต้องใช้รหัสผ่านปัจจุบัน และ API ต้องมี `SMTP_HOST` กับ `APP_BASE_URL`

## อีเมลและการแจ้งเตือนบนโทรศัพท์

อีเมลและข้อความถึงโทรศัพท์รออยู่ในฐานข้อมูลแบบเข้ารหัส (ด้วย `TWO_FACTOR_KEY` หรือ `JWT_SECRET`) จนกว่าจะส่งสำเร็จ

- หากเซิร์ฟเวอร์อีเมลล่ม ระบบจะลองใหม่หลัง 10 วินาที แล้วห่างขึ้นจนถึงทุกชั่วโมง จนกว่าจะไม่มีใครต้องการแล้ว (ลิงก์ตั้งรหัสผ่านใหม่ 30 นาที อีเมลอื่นไม่เกินหนึ่งวัน) Alert `EmailsDelayed` จะแจ้งเมื่อรอนานกว่า 15 นาที
- อีเมลอาจมาถึงสองครั้งหาก Instance หยุดทันทีหลังส่ง และหากเปลี่ยนคีย์ อีเมลที่รออยู่จะหายไป
- **อีเมลสรุป**: ผู้จัดการและ HR เลือกรับรายวันหรือรายสัปดาห์ได้ในการตั้งค่าบัญชี ส่งวันจันทร์ถึงศุกร์เวลา `SUMMARY_EMAIL_HOUR` (UTC) เฉพาะอีเมลที่ยืนยันแล้ว
- **ติดตั้งเป็นแอป**: ติดตั้งจากเมนูของเบราว์เซอร์ได้ ต้องใช้ HTTPS (ยกเว้น `localhost`) เมื่อออฟไลน์จะมีหน้าแจ้ง และไม่เก็บข้อมูลการลาไว้ในเครื่อง
- **แจ้งเตือนแม้ปิดแอป**: แต่ละคนเปิดได้ต่ออุปกรณ์ในการตั้งค่าบัญชี ข้อความบอกเพียงว่ามีความเคลื่อนไหว สร้างคีย์ด้วย `node scripts/push/generate-key.mjs` แล้วใส่ใน `.env` เก็บคีย์ไว้ เพราะหากเปลี่ยน ทุกอุปกรณ์ต้องเปิดใหม่ บน iPhone ต้องใช้ iOS 16.4 ขึ้นไปและเพิ่มแอปไปที่หน้าจอโฮมก่อน

## วันลา

ใบลาหักวันลาทันทีที่ยื่น โดยนับเฉพาะวันทำงานของแต่ละคนที่ไม่ใช่วันหยุด คือวันจันทร์ถึงวันศุกร์ เว้นแต่ HRAdmin กำหนดเป็นอย่างอื่น (`PATCH /api/admin/users/{id}/working-days`) และคืนเท่าที่หักไปเมื่อถูกปฏิเสธ ยกเลิก หรือหมดอายุ

- **วันลาแยกตามปี** การลาข้ามปีหักวันของแต่ละปีตามวันที่ลาจริง และคืนวันให้ปีที่จ่ายไป ปีที่ยังไม่ยกยอดใช้จำนวนวันเริ่มต้นไปก่อน
- **การยกยอดเริ่มปีใหม่** ให้วันลาของปี ยกวันลาพักร้อนที่เหลือไม่เกินเพดาน และหักวันที่จองล่วงหน้าแล้ว หากมีคนจองเกินจำนวนที่จะได้ ระบบตอบ `409 LEAVE_ALREADY_BOOKED` พร้อมรายชื่อ
- **ดูตัวอย่างก่อนยกยอดได้** `POST /api/admin/rollover/preview` แสดงวันลาใหม่ของทุกคน วันที่จะหายไป และผู้ที่จองเกิน โดยไม่เปลี่ยนข้อมูล หน้าผู้ดูแลระบบแสดงตัวอย่างนี้ก่อนยกยอดทุกครั้ง
- **วันลายกยอดถูกใช้ก่อน** และหมดอายุในวันที่ HRAdmin กำหนดใน[นโยบายการลา](#นโยบายการลา)ได้ ผู้ที่ยังเหลืออยู่ได้รับการแจ้งเตือนล่วงหน้า 30 วัน ใบลาใช้วันเหล่านี้ทันทีที่ยื่น แม้ลาหลังวันหมดอายุ ส่วนวันที่ยกยอดมาก่อนมีกฎนี้ไม่หมดอายุ
- **ผู้ที่เข้างานระหว่างปี** ได้วันลาพักร้อนตามจำนวนเดือนที่เหลือ ปัดขึ้นทีละครึ่งวัน HRAdmin ปิดได้ใน[นโยบายการลา](#นโยบายการลา)
- **วันทำงานที่เปลี่ยนใหม่** มีผลกับใบลาใหม่และใบลาที่แก้ไข ใบลาเดิมใช้วันเท่าเดิม ส่วนการลดวันลาต่อปีของคนที่ทำงานไม่เต็มเวลาเปิดได้ใน[นโยบายการลา](#นโยบายการลา)
- **วันหยุดที่เพิ่มใหม่** ซึ่งตรงกับวันที่ลาไว้จะคืนวันลาและแจ้งเตือนผู้ลา ส่วนการลบวันหยุดไม่หักวันลาเพิ่ม
- **ประวัติวันลา** (`/leave/history`) บอกว่าวันลาเปลี่ยนเมื่อไร เพราะอะไร และโดยใคร HRAdmin ดูของทุกคนได้

## ใครเป็นผู้พิจารณา

- ผู้จัดการหรือผู้รับมอบอำนาจพิจารณาใบลาของทีม
- HRAdmin พิจารณาใบลาของผู้ที่ไม่มีผู้จัดการ รวมถึงใบลาของผู้จัดการเอง ส่วน HRAdmin ไม่มีวันลาในระบบนี้
- อนุมัติหลายใบลาพร้อมกันได้ ระบบตรวจทีละใบ บางใบจึงอาจไม่ผ่านขณะที่ใบอื่นได้รับอนุมัติ
- HRAdmin บันทึกการลาให้ผู้อื่นได้ เช่น พนักงานที่โทรมาลาป่วย ใบลาได้รับอนุมัติทันทีและไม่ตรวจการแจ้งล่วงหน้ากับโควตาทีม แต่ยังตรวจวันลาคงเหลือและวันที่ซ้อนกัน เฉพาะ HRAdmin เท่านั้นที่ยกเลิกใบลานี้ได้ และประวัติกิจกรรมบอกว่าใครบันทึก

- พนักงาน ผู้จัดการ และ HRAdmin เขียนความคิดเห็นในใบลาได้ ผู้อื่นได้รับการแจ้งเตือนที่ไม่มีข้อความ ความคิดเห็นแก้ไขหรือลบไม่ได้
- พนักงานและผู้จัดการบันทึกใบลาเป็นฉบับร่างไว้ส่งภายหลังได้ (สูงสุด 10 ฉบับ) ฉบับร่างไม่ใช้วันลา และมีแต่เจ้าของที่เห็น
- ทุกคนดาวน์โหลดข้อมูลของตนเป็นไฟล์ ZIP ได้ในการตั้งค่าบัญชี (`GET /api/my-data`)

## วันหยุดชดเชยจากการทำงานล่วงเวลา

พนักงานและผู้จัดการขอวันหยุดครึ่งวันหรือหนึ่งวันสำหรับการทำงานล่วงเวลาได้ภายใน 90 วัน (`POST /api/overtime-requests`) ผู้จัดการเป็นผู้พิจารณา หรือ HRAdmin หากไม่มีผู้จัดการ

- วันที่ได้รับอนุมัติใช้กับประเภท `Compensatory` และหมดอายุ 90 วันหลังการอนุมัติ หรือตาม[นโยบายการลา](#นโยบายการลา)
- ใบลาใช้วันที่หมดอายุก่อนเป็นอันดับแรก โดยนับจากวันสุดท้ายของการลา
- ใบลาที่ถูกยกเลิกหรือปฏิเสธคืนวันพร้อมวันหมดอายุเดิม การยกยอดประจำปีไม่เปลี่ยนวันเหล่านี้

## แผนกและวันที่ห้ามลา

HRAdmin ดูแลรายการแผนก (`/api/departments`) เมื่อเพิ่มแผนกแรก ระบบจะนำชื่อที่ผู้ใช้มีอยู่แล้วเข้ารายการให้ด้วย ชื่อใหม่เปลี่ยนให้ทุกคนในแผนก และลบได้เฉพาะแผนกที่ไม่มีคน

HRAdmin ห้ามลาในบางวันได้ ทั้งสำหรับทุกคนหรือแผนกเดียว (`/api/blocked-periods`):

- ใบลาที่มีวันทำงานตรงกับวันเหล่านี้ได้ `409 LEAVE_BLOCKED` พร้อมวันที่และเหตุผล
- ลาป่วยและประเภทที่ไม่นับโควตาทีมลาได้เสมอ และ HRAdmin ยังบันทึกการลาให้ได้
- ใบลาที่ส่งไว้ก่อนยังคงอยู่

## โควตาการลาพร้อมกันของทีม

ผู้จัดการสามารถกำหนดจำนวนคนสูงสุดในทีมที่ลาพร้อมกันในวันเดียวกัน (`MaxAwayPerDay`) หากไม่กำหนดจะไม่จำกัด:
- ใบลานับโควตาทันทีที่ยื่น (`Pending`) และคืนโควตาเมื่อถูกปฏิเสธ ยกเลิก หรือหมดอายุ
- วันที่เต็มจะตอบกลับ `409 TEAM_DAY_FULL` พร้อมวันที่เต็ม และหน้าปฏิทินจะปิดวันเต็มใน 1 ปีข้างหน้าเป็นสีเทา
- การลาป่วย (`Sick`) ไม่ถูกจำกัดและไม่กินโควตาทีม
- วันที่ผู้ขอลาไม่ได้ทำงานไม่มีวันเต็ม เช่นเดียวกับการหักวันลา

## นโยบายการลา

HRAdmin ตั้งค่าได้ในหน้าผู้ดูแลระบบ (`PUT /api/leave-policy`) และมีผลตั้งแต่ตอนนั้นเป็นต้นไป

| กฎ | ค่าเริ่มต้น | ผล |
| --- | --- | --- |
| วันลาพักร้อนและลาป่วยเริ่มต้น | 10 และ 5 | จำนวนวันที่คนใหม่ได้รับ ยอดของคนเดิมไม่เปลี่ยน |
| วันลาพักร้อนตามเดือนในปีแรก | เปิด | ผู้ที่เข้างานเดือนตุลาคมได้ 3 ใน 12 เดือน ปัดขึ้นทีละครึ่งวัน หากปิดจะได้ครบทันที |
| วันลาพักร้อนเพิ่มตามอายุงาน | ไม่มี | เช่น เพิ่ม 1 วันเมื่อครบ 3 ปี นับเฉพาะขั้นสูงสุดที่ถึงในวันที่ 1 มกราคม เริ่มใช้ในการยกยอดครั้งถัดไป |
| ลดวันลาของคนที่ทำงานไม่เต็มเวลา | ปิด | ทำงาน 3 จาก 5 วันได้ 60% ของวันลาพักร้อนและลาป่วย ปัดขึ้นทีละครึ่งวัน เริ่มใช้ในการยกยอดครั้งถัดไป |
| ฝ่ายบุคคลต้องอนุมัติด้วยตั้งแต่ | 0 วัน (ไม่ต้อง) | ตั้งแต่จำนวนวันนี้ ใบลาต้องได้รับอนุมัติจาก HRAdmin หลังผู้จัดการ |
| วันหยุดชดเชยหมดอายุหลังจาก | 90 วัน | นับจากวันที่อนุมัติ วันที่มีอยู่แล้วใช้วันหมดอายุเดิม |
| แจ้งลาพักร้อนล่วงหน้า | 0 วัน | ใบลาที่เริ่มเร็วกว่านี้ถูกปฏิเสธด้วย `400 NOTICE_TOO_SHORT` |
| ลาป่วยต้องแนบไฟล์ตั้งแต่ | 0 วัน (ไม่ต้องแนบ) | ตั้งแต่จำนวนวันนี้ขึ้นไป ผู้จัดการอนุมัติได้เมื่อมีไฟล์แนบเท่านั้น มิฉะนั้นได้ `409 ATTACHMENT_REQUIRED` พนักงานยื่นก่อนแล้วแนบไฟล์ทีหลังได้ |
| วันลายกยอดหมดอายุวันที่ | ไม่หมดอายุ | วันของปี เช่น `03-31` วันที่เหลือจากปีก่อนจะหายไปหลังวันนั้น หากวันนั้นผ่านไปแล้วจะเริ่มใช้ปีหน้า |
| เก็บไฟล์แนบ | 0 เดือน (ตลอดไป) | ไฟล์ของการลาที่สิ้นสุดนานกว่านี้ถูกลบและ**กู้คืนไม่ได้** ส่วนใบลายังอยู่ |
| เก็บการแจ้งเตือน | 0 เดือน (ตลอดไป) | การแจ้งเตือนที่เก่ากว่านี้ถูกลบ |
| ย้ายประวัติกิจกรรมไปเป็นไฟล์หลังจาก | 0 เดือน (ไม่ย้าย) | แต่ละเดือนที่เก่ากว่านี้กลายเป็นไฟล์ CSV ในที่เก็บไฟล์แนบและออกจากรายการ HR ดาวน์โหลดได้ในหน้าผู้ดูแลระบบ |

## ประเภทการลา

ลาพักร้อน ลาป่วย ลากิจ และลาหยุดชดเชยมีอยู่เสมอและใช้กฎจากนโยบายการลา HRAdmin เพิ่มประเภทอื่นได้ในหน้าผู้ดูแลระบบ (`POST /api/leave-types`) เช่น ลาเรียนหรือลาคลอด โดยแต่ละประเภทมีกฎของตัวเอง

| กฎ | ผล |
| --- | --- |
| วันต่อปี | พนักงานทุกคนได้รับทันทีเป็นยอดแยก หากเว้นว่างคือไม่มีวันลาคงเหลือ และเปลี่ยนภายหลังไม่ได้ |
| แจ้งล่วงหน้า และต้องแนบไฟล์ตั้งแต่ | เหมือนกฎในนโยบายการลา แต่ใช้กับประเภทนี้ |
| นับรวมในโควตาของทีม | ปิดสำหรับการลาที่เลื่อนไม่ได้ เช่น ลาคลอด |
| พนักงานขอลาได้ | ปิดเพื่อซ่อนประเภทนี้ ใบลาเดิมยังใช้ประเภทนี้ต่อ จึงไม่มีการลบประเภทการลา |

- ใบลา อีเวนต์ และไฟล์ CSV ใช้ชื่อภาษาอังกฤษ จึงเปลี่ยนไม่ได้ ส่วนชื่อภาษาไทยเปลี่ยนได้
- วันต่อปีที่แก้ใหม่มีผลกับพนักงานใหม่และการยกยอดครั้งถัดไป HRAdmin ปรับยอดของพนักงานรายคนได้เหมือนประเภทอื่น
- การยกยอดประจำปีตั้งยอดเหล่านี้กลับเป็นวันต่อปี เฉพาะลาพักร้อนเท่านั้นที่ยกวันไปปีถัดไปได้

## ไฟล์แนบ

พนักงานแนบไฟล์ PDF, PNG, JPEG หรือ WebP ขนาดไม่เกิน 5 MB กับใบลาได้ เช่น ใบรับรองแพทย์ ผู้จัดการและ HRAdmin เปิดดูได้ และพนักงานลบไฟล์ได้ระหว่างที่ใบลายังรอพิจารณา

ไฟล์อยู่ในโฟลเดอร์ `ATTACHMENTS_DIR` ซึ่ง API ทุก Instance ต้องใช้ร่วมกัน Docker Compose ใช้ Volume `attachments_data` ส่วน `pg_dump` ไม่มีไฟล์เหล่านี้ สคริปต์ใน `scripts/backup/` จึงสำรองทั้งสองอย่าง

หากต้องการเก็บไฟล์ใน S3 ให้ตั้ง `ATTACHMENTS_S3_*` ใน `.env` และลองในเครื่องได้ด้วย `docker compose --profile s3 up --build` ก่อนเปลี่ยนให้[ย้ายไฟล์เดิม](scripts/backup/README.md#move-the-attachments-to-s3) (ภาษาอังกฤษ)

## งานพื้นหลัง (Background Services)

`LeaveRequestExpiryService` ทำงานทุก 1 ชั่วโมงด้วย `PeriodicTimer` เพื่อปรับใบลา `Pending` ที่เลย `ExpiresAt` เป็น `Expired` คืนวันลา และส่งอีเวนต์ `Expired` ลง Outbox เพื่อแจ้งเตือนพนักงาน

`LeaveRequestReminderService` ทำงานทุก 1 ชั่วโมงเช่นกัน โดยเตือนผู้จัดการ (หรือ HRAdmin หากไม่มีผู้จัดการ) หนึ่งครั้งเมื่อใบลารอเกิน 48 ชั่วโมง และอีกหนึ่งครั้งเมื่อจะหมดอายุภายใน 3 วัน

`LeaveMaintenanceService` ทำงานทุก 1 ชั่วโมง โดยปิดบัญชีของผู้ที่พ้นวันทำงานวันสุดท้าย เตือนเรื่องวันลายกยอดที่จะหมดอายุและตัดออกเมื่อถึงกำหนด และลบไฟล์แนบที่เก่ากว่านโยบายกำหนด ส่วน `NotificationCleanupService` ลบการแจ้งเตือนเก่าวันละครั้ง

## การจัดการการทำงานพร้อมกัน (Concurrency)

![การควบคุมการทำงานพร้อมกันและ Outbox Pipeline](docs/images/concurrency-outbox-visual.jpg)

- **Row Locks และลำดับการล็อก**: ล็อก `EmployeeProfiles` → `ManagerProfiles` → `LeaveRequests` ตามลำดับเสมอ เพื่อกันการใช้วันลาซ้ำและลดโอกาส Deadlock
- **Retry อัตโนมัติ**: หากเกิด Deadlock `TransactionRunner` ล้าง `ChangeTracker` และลองรันซ้ำอัตโนมัติสูงสุด 3 ครั้ง
- **Optimistic Versioning (`xmin`)**: ส่ง `version` กลับตอนแก้ไขหรืออนุมัติ/ปฏิเสธ หากมีการเปลี่ยนแปลงตัดหน้าจะได้ `409 CONCURRENT_MODIFICATION`
- **แนวป้องกันระดับฐานข้อมูล**: `CHECK` Constraint ห้ามวันลาติดลบ และ Partial Unique Index กันคำขอซ้ำสำหรับใบลาที่ยัง Active

## ระบบอีเวนต์ (Events)

ทุกการเปลี่ยนแปลงใบลาจะบันทึก `LeaveEvent` ลง `messaging."OutboxEvents"` ใน Transaction เดียวกัน จากนั้น `OutboxPublisher` ส่งเข้า Kafka Topic `leave-events` และ `LeaveEventConsumer` บันทึกแจ้งเตือนลง PostgreSQL แบบกันซ้ำด้วย `ON CONFLICT ("Id") DO NOTHING` แล้วส่งผ่าน SignalR (และ Redis Backplane) ไปยังเบราว์เซอร์ ดูรายละเอียดเต็มได้ที่ [สัญญาข้อมูล Leave Event](docs/th/events/leave-events.md)

### Webhook และอีเวนต์ที่ล้มเหลว

- HR เพิ่มที่อยู่ของระบบอื่น เช่น ระบบเงินเดือน ในหน้าผู้ดูแลระบบได้ ระบบนั้นได้รับข้อความเมื่อการลาได้รับอนุมัติ เปลี่ยน หรือยกเลิก โดยไม่มีเหตุผลของพนักงาน รูปแบบข้อความและวิธีตรวจลายเซ็นอยู่ใน [README ภาษาอังกฤษ](README.md#webhooks)
- หากส่งไม่ถึง ระบบจะลองใหม่หลัง 1 นาที 10 นาที 1 ชั่วโมง 6 ชั่วโมง และ 24 ชั่วโมง ข้อความอาจมาถึงซ้ำหรือสลับลำดับได้
- อีเวนต์ที่ล้มเหลวครบ 4 ครั้งอยู่ในหน้าผู้ดูแลระบบใต้ "การแจ้งเตือนที่ล้มเหลว" และ HR ลองอีกครั้งได้ที่นั่น

### คีย์สำหรับระบบอื่น

HR สร้างคีย์ในหน้าการดูแลระบบใต้ "ระบบ" เพื่อให้ระบบอื่น เช่น ระบบเงินเดือน อ่านการลาที่อนุมัติหรือยกเลิกแล้วที่ `/api/integration/leave` ด้วย Header `X-Api-Key` เท่านั้น ไม่มีเหตุผลหรือความคิดเห็น แต่เห็นประเภทการลา เช่น `Sick` คีย์แสดงครั้งเดียว กำหนดวันสุดท้ายได้ และหยุดทำงานทันทีเมื่อลบ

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
- **Prometheus & Alerts (19 กฎ)**: `http://localhost:9190/alerts`
- **Alertmanager**: `http://localhost:9093` ส่ง Alert ทางอีเมล ค่าเริ่มต้นส่งเข้า Mailpit (`http://localhost:8025`) เท่านั้น หากใช้งานจริงให้คัดลอก `docker/alertmanager/alertmanager.yml` ไปไว้นอก Git แก้ผู้รับ แล้วตั้ง `ALERTMANAGER_CONFIG` เป็นพาธของไฟล์นั้น
- **Jaeger**: `http://localhost:16687`

ดูคู่มือเต็มได้ที่ [คู่มือปฏิบัติการ Observability และ Alerts](docs/th/observability/operations-and-alerts.md)

## Health Check Endpoints

| Endpoint | วัตถุประสงค์ | สิ่งที่ตรวจ |
| --- | --- | --- |
| `GET /health` | ตรวจสุขภาพเต็มรูปแบบ (Docker ใช้) | App + PostgreSQL |
| `GET /health/live` | Liveness | โปรเซส App เท่านั้น |
| `GET /health/ready` | Readiness | รายการแท็ก `ready` (PostgreSQL) |

## ตัวแปรสภาพแวดล้อม

ตัวอย่างค่าทั้งหมดอยู่ใน `.env.example` และคำอธิบายครบทุกตัวอยู่ใน [README ภาษาอังกฤษ](README.md#environment-variables) ตัวที่ใช้บ่อย:

| ตัวแปร | ความหมาย |
| --- | --- |
| `JWT_SECRET` | คีย์ลงนาม JWT อย่างน้อย 32 ตัวอักษร |
| `TWO_FACTOR_KEY` | ไม่บังคับ ใช้เข้ารหัสคีย์ของการยืนยันสองขั้นตอน อย่างน้อย 32 ตัวอักษร หากไม่มีจะใช้ `JWT_SECRET` |
| `JWT_SECRET_PREVIOUS` | ไม่บังคับ คีย์เดิมหลังเปลี่ยน `JWT_SECRET` ซึ่ง Token ยังใช้ได้ชั่วคราว บน Production ต้องตั้ง `TWO_FACTOR_KEY` ด้วย |
| `WEBHOOK_ALLOWED_HOSTS` | ไม่บังคับ โฮสต์ในเครือข่ายภายในที่ Webhook เรียกได้ คั่นด้วยจุลภาค |
| `PUSH_PRIVATE_KEY`, `PUSH_CONTACT`, `PUSH_EXTRA_HOSTS` | ไม่บังคับ การแจ้งเตือนขณะปิดแอป: คีย์ ที่อยู่ติดต่อ (`mailto:` หรือ `https://`) และบริการ Push อื่น |
| `SUMMARY_EMAIL_HOUR` | ไม่บังคับ ชั่วโมง (UTC) ของอีเมลสรุป ค่าเริ่มต้น `1` คือ 8 โมงเช้าในไทย |
| `BACKUP_*` | สำหรับโปรไฟล์ `backup` ดู[คู่มือการสำรองข้อมูล](scripts/backup/README.md#automatic-backups) |
| `BACKEND_MEMORY`, `BACKEND_CPUS`, `POSTGRES_MEMORY`, `POSTGRES_CPUS`, `KAFKA_CPUS` | ไม่บังคับ ขีดจำกัดของคอนเทนเนอร์ ค่าเริ่มต้น `1g` และ `2` |
| `OIDC_AUTHORITY`, `OIDC_CLIENT_ID`, `OIDC_CLIENT_SECRET`, `OIDC_NAME` | ไม่บังคับ [เข้าสู่ระบบด้วยบัญชีของบริษัท](#เข้าสู่ระบบด้วยบัญชีของบริษัท) |
| `LEAVE_VERSION` | ไม่บังคับ เวอร์ชันของอิมเมจที่ `docker-compose.prod.yml` ใช้ เช่น `1.2.0` |
| `LOGIN_HISTORY_RETENTION_DAYS` | จำนวนวันที่เก็บประวัติการเข้าสู่ระบบ ค่าเริ่มต้น `365` และ `0` คือเก็บตลอดไป |
| `FRONTEND_PORT` | พอร์ตของ Nginx ทางเข้าเดียวของแอปและ API |
| `BACKEND_REPLICAS` | จำนวน Instance ของ API ค่าเริ่มต้น `2` |
| `APP_BASE_URL` | ที่อยู่ของแอปสำหรับลิงก์ในอีเมล ต้องตั้งเมื่อใช้งานจริง |
| `ATTACHMENTS_S3_BUCKET` | เก็บไฟล์แนบใน S3 แทน `ATTACHMENTS_DIR` |
| `ATTACHMENTS_DIR` | โฟลเดอร์ไฟล์แนบที่ทุก Instance ใช้ร่วมกัน (Docker Compose ตั้งให้แล้ว) |
| `COOKIE_SECURE` | ตั้ง `true` เมื่อใช้ HTTPS |
| `SMTP_HOST`, `SMTP_PORT`, `SMTP_FROM` | เซิร์ฟเวอร์อีเมล ค่าเริ่มต้นใน Docker Compose คือ Mailpit |
| `ALERTMANAGER_CONFIG` | พาธของไฟล์ตั้งค่า Alertmanager ของคุณเอง |

## รายการ API Endpoints

คำตอบทั้งหมดใช้รูปแบบ `{ success, data, message, code }` และรายการแบบแบ่งหน้าใช้ `{ items, nextCursor }` (ค่าเริ่มต้น `limit=20`, สูงสุด `100`):

| Method | Path | ผู้มีสิทธิ์ | หน้าที่ |
| --- | --- | --- | --- |
| POST | `/api/auth/register` | ผู้มีคำเชิญ | สมัครด้วยบทบาทตามคำเชิญและรับโทเค็น |
| POST | `/api/auth/invitation` | ผู้มีคำเชิญ | ดูว่ารหัสเชิญเป็นของบทบาทและชื่อใด และแผนกที่เลือกได้ |
| POST | `/api/auth/login` | ทุกคน | เข้าสู่ระบบและรับโทเค็น |
| POST | `/api/auth/refresh` | ผู้มี Refresh Token | หมุนเวียน Refresh Token (จากคุกกี้หรือ Body) |
| POST | `/api/auth/logout` | ผู้มี Refresh Token | เพิกถอน Refresh Token และลบคุกกี้ |
| POST | `/api/auth/logout-all` | ผู้ล็อกอิน | เพิกถอน Refresh Token ทั้งหมดของตน |
| GET | `/api/auth/sessions` | ผู้ล็อกอิน | ดูอุปกรณ์ที่เข้าสู่ระบบอยู่ (`isCurrent` คือเครื่องนี้) |
| DELETE | `/api/auth/sessions/{id}` | ผู้ล็อกอิน | ให้อุปกรณ์หนึ่งเครื่องออกจากระบบทันที |
| POST | `/api/auth/change-password` | ผู้ล็อกอิน | เปลี่ยนรหัสผ่านโดยยืนยันรหัสเดิม และออกจากระบบทุกอุปกรณ์ |
| POST | `/api/auth/forgot-password` | ทุกคน | ส่งลิงก์ตั้งรหัสผ่านใหม่ทางอีเมล คำตอบเหมือนกันเสมอ |
| POST | `/api/auth/reset-password` | ผู้มีลิงก์ | ตั้งรหัสผ่านใหม่ด้วย `token` จากลิงก์ และออกจากระบบทุกอุปกรณ์ |
| GET | `/api/auth/company` | ทุกคน | ดูว่าเข้าสู่ระบบด้วยบัญชีของบริษัทได้หรือไม่ |
| POST | `/api/auth/company/start` | ทุกคน | รับที่อยู่ของผู้ให้บริการเพื่อเข้าสู่ระบบ |
| GET | `/api/auth/company/callback` | ผู้ให้บริการ | กลับจากผู้ให้บริการและเปิดแอป |
| GET | `/api/auth/company/link` | ผู้ล็อกอิน | ดูบัญชีของบริษัทที่เชื่อมต่ออยู่ |
| POST | `/api/auth/company/link` | ผู้ล็อกอิน | เชื่อมต่อบัญชีของบริษัท ต้องส่ง `currentPassword` |
| DELETE | `/api/auth/company/link` | ผู้ล็อกอิน | ยกเลิกการเชื่อมต่อ |
| GET | `/api/auth/two-factor` | ผู้ล็อกอิน | ดูว่าต้องใช้รหัสตอนเข้าสู่ระบบหรือไม่ และเหลือรหัสกู้คืนกี่ชุด |
| POST | `/api/auth/two-factor/setup` | ผู้ล็อกอิน | รับคีย์สำหรับแอปยืนยันตัวตน ต้องส่ง `currentPassword` |
| POST | `/api/auth/two-factor/enable` | ผู้ล็อกอิน | เปิดใช้ด้วย `code` จากแอป และรับรหัสกู้คืน 8 ชุดครั้งเดียว |
| POST | `/api/auth/two-factor/disable` | ผู้ล็อกอิน | ปิดใช้ด้วย `currentPassword` และ `code` |
| POST | `/api/leave-requests` | Employee, Manager, HRAdmin | ยื่นใบลา (ตรวจซ้ำ ซ้อนทับ วันลา และโควตาทีม) HRAdmin ส่ง `employeeId` เพื่อบันทึกการลาที่อนุมัติแล้วให้ผู้อื่น |
| GET | `/api/leave-requests` | ทุกบทบาท | ดูรายการใบลาตามสิทธิ์พร้อมตัวกรองสถานะ ประเภท และวันที่ ผู้จัดการใช้ `own=true` ดูของตัวเอง และ HRAdmin ใช้ `withoutManager=true` ดูใบลาที่ตนต้องพิจารณา |
| GET | `/api/leave-requests/{id}` | เจ้าของ, ผู้จัดการ, HRAdmin | ดูรายละเอียดใบลา 1 ฉบับ |
| PUT | `/api/leave-requests/{id}` | Employee | แก้ไขใบลา `Pending` ของตน (ต้องส่ง `version`) |
| PATCH | `/api/leave-requests/{id}/cancel` | Employee, Manager, HRAdmin | ยกเลิกใบลา `Pending` ของตนและคืนวันลา HRAdmin ยกเลิกใบลาที่ HRAdmin บันทึกได้ |
| PATCH | `/api/leave-requests/{id}/request-cancellation` | Employee, Manager | ขอให้ผู้จัดการหรือ HRAdmin ยกเลิกใบลาที่อนุมัติแล้ว พร้อมเหตุผล |
| PATCH | `/api/leave-requests/{id}/cancellation/approve` | Manager, HRAdmin | ยกเลิกใบลาที่อนุมัติแล้วและคืนวันลา |
| PATCH | `/api/leave-requests/{id}/cancellation/decline` | Manager, HRAdmin | ไม่ยกเลิก ใบลายังอนุมัติอยู่ |
| PATCH | `/api/leave-requests/{id}/approve` | Manager, HRAdmin | อนุมัติใบลาของลูกทีม (ส่ง `?version=` ได้) ได้ `409 ATTACHMENT_REQUIRED` เมื่อนโยบายกำหนดให้แนบไฟล์ |
| POST | `/api/leave-requests/approve` | Manager, HRAdmin | อนุมัติพร้อมกันไม่เกิน 100 ใบ และบอกผลของแต่ละใบ |
| PATCH | `/api/leave-requests/{id}/reject` | Manager, HRAdmin | ปฏิเสธใบลาพร้อมเหตุผล 10–1000 ตัวอักษร |
| POST | `/api/leave-requests/{id}/attachments` | Employee | แนบไฟล์ PDF/PNG/JPEG/WebP (ไม่เกิน 5 MB) |
| GET | `/api/leave-requests/{id}/attachments` | เจ้าของ, ผู้จัดการ/ผู้รับมอบอำนาจ, HRAdmin | ดูรายการไฟล์แนบของใบลา |
| GET | `/api/leave-requests/{id}/attachments/{attachmentId}` | เจ้าของ, ผู้จัดการ/ผู้รับมอบอำนาจ, HRAdmin | ดาวน์โหลดไฟล์แนบ |
| DELETE | `/api/leave-requests/{id}/attachments/{attachmentId}` | Employee | ลบไฟล์แนบของใบลา `Pending` |
| GET | `/api/leave-requests/{id}/comments` | เจ้าของ, ผู้จัดการ/ผู้รับมอบอำนาจ, HRAdmin | ดูความคิดเห็นของใบลา |
| POST | `/api/leave-requests/{id}/comments` | เจ้าของ, ผู้จัดการ/ผู้รับมอบอำนาจ, HRAdmin | เขียนความคิดเห็น ไม่เกิน 1,000 ตัวอักษร |
| GET | `/api/overtime-requests?toDecide=` | ผู้ล็อกอิน | ดูคำขอวันหยุดชดเชยของตน หรือที่ต้องพิจารณาด้วย `toDecide=true` |
| GET | `/api/overtime-requests/balance` | Employee, Manager | ดูวันหยุดชดเชยคงเหลือและวันหมดอายุ |
| POST | `/api/overtime-requests` | Employee, Manager | ขอวันหยุดชดเชย 0.5 หรือ 1 วัน |
| PATCH | `/api/overtime-requests/{id}/cancel` | Employee, Manager | ยกเลิกคำขอที่รอพิจารณาของตน |
| PATCH | `/api/overtime-requests/{id}/approve` | Manager, HRAdmin | อนุมัติคำขอ |
| PATCH | `/api/overtime-requests/{id}/reject` | Manager, HRAdmin | ปฏิเสธคำขอพร้อมเหตุผล |
| GET | `/api/my-data` | ผู้ล็อกอิน | ดาวน์โหลดข้อมูลทั้งหมดของตนเป็น ZIP |
| GET | `/api/leave-drafts` | ผู้ล็อกอิน | ดูฉบับร่างของตน |
| POST | `/api/leave-drafts` | Employee, Manager | บันทึกฉบับร่าง (สูงสุด 10) |
| PUT | `/api/leave-drafts/{id}` | Employee, Manager | แทนที่ทุกอย่างในฉบับร่าง |
| DELETE | `/api/leave-drafts/{id}` | ผู้ล็อกอิน | ลบฉบับร่าง |
| GET | `/api/departments` | HRAdmin | ดูแผนกและจำนวนคน |
| POST | `/api/departments` | HRAdmin | เพิ่มแผนก |
| PUT | `/api/departments/{id}` | HRAdmin | เปลี่ยนชื่อแผนกให้ทุกคนในแผนก |
| DELETE | `/api/departments/{id}` | HRAdmin | ลบแผนกที่ไม่มีคน |
| GET | `/api/blocked-periods` | ผู้ล็อกอิน | ดูวันที่ห้ามลา |
| POST | `/api/blocked-periods` | HRAdmin | ห้ามลาสำหรับแผนกเดียวหรือทุกคน |
| DELETE | `/api/blocked-periods/{id}` | HRAdmin | อนุญาตให้ลาอีกครั้ง |
| GET | `/api/leave-availability?from=&to=` | Employee, Manager | ดูวันลาคงเหลือของปีนี้และปีถัดไป และวันที่ทีมเต็ม |
| GET | `/api/leave-balance/history?employeeId=` | ผู้ล็อกอิน | ดูว่าวันลาของตนเปลี่ยนเมื่อไรและเพราะอะไร HRAdmin ดูของทุกคนได้ |
| GET | `/api/team/leave-limit` | Manager | ดูโควตาการลาพร้อมกันของทีม |
| PUT | `/api/team/leave-limit` | Manager | ตั้งโควตาทีม หรือ `null` เพื่อไม่จำกัด |
| GET | `/api/team/calendar?from=&to=` | ผู้ล็อกอิน | ดูการลาของทีม (รออนุมัติ/อนุมัติแล้ว) และวันหยุดในช่วงวันที่ |
| GET | `/api/team/calendar/feed-token` | ผู้ล็อกอิน | รับโทเค็นปฏิทิน iCal (`.ics`) ของตน |
| POST | `/api/team/calendar/feed-token/rotate` | ผู้ล็อกอิน | เปลี่ยนโทเค็นปฏิทิน iCal |
| GET | `/api/team/calendar.ics?token=&lang=` | ผู้ถือโทเค็น | สมัครรับปฏิทิน iCalendar ของการลาในทีมและวันหยุด |
| GET | `/api/team/delegations` | Manager | ดูการมอบอำนาจอนุมัติที่มีผลอยู่และที่กำหนดไว้ |
| POST | `/api/team/delegations` | Manager | มอบอำนาจอนุมัติให้ผู้จัดการคนอื่นตามช่วงวันที่ |
| DELETE | `/api/team/delegations/{id}` | Manager | เพิกถอนการมอบอำนาจ |
| GET | `/api/leave-policy` | ผู้ล็อกอิน | ดูนโยบายการลาขององค์กร |
| PUT | `/api/leave-policy` | HRAdmin | แก้ไขนโยบายการลาขององค์กร |
| GET | `/api/leave-types` | ผู้ล็อกอิน | ดูประเภทการลาพร้อมกฎ รวมประเภทที่ซ่อนอยู่ |
| POST | `/api/leave-types` | HRAdmin | เพิ่มประเภทการลาและให้วันลาแก่พนักงานทุกคน |
| PUT | `/api/leave-types/{name}` | HRAdmin | แก้กฎของประเภทการลาที่เพิ่มเอง หรือซ่อน |
| GET | `/api/public-holidays?from=&to=` | ผู้ล็อกอิน | ดูวันหยุดที่ไม่หักวันลาและไม่นับโควตาทีม |
| POST | `/api/public-holidays` | HRAdmin | เพิ่มวันหยุด และคืนวันลาให้ผู้ที่ลาตรงกับวันนั้น (`leaveAdjusted`) |
| POST | `/api/public-holidays/import` | HRAdmin | เพิ่มวันหยุดที่ยังไม่มีจากไฟล์ `.csv` หรือ `.ics` |
| DELETE | `/api/public-holidays/{id}` | HRAdmin | ลบวันหยุด |
| GET | `/api/notifications` | ผู้ล็อกอิน | ดูรายการแจ้งเตือนพร้อม `unreadCount` |
| PATCH | `/api/notifications/{id}/read` | ผู้ล็อกอิน | ทำเครื่องหมายว่าอ่านแล้ว 1 รายการ |
| PATCH | `/api/notifications/read-all` | ผู้ล็อกอิน | ทำเครื่องหมายว่าอ่านแล้วทั้งหมด |
| GET | `/api/notifications/preferences` | ผู้ล็อกอิน | ดูการตั้งค่าแจ้งเตือนทางอีเมล |
| PUT | `/api/notifications/preferences` | ผู้ล็อกอิน | เปิด/ปิดการแจ้งเตือนทางอีเมลและตั้งที่อยู่อีเมล (เปลี่ยนอีเมลต้องส่ง `currentPassword`) และอีเมลสรุป `summaryEmail` เป็น `Off`, `Daily` หรือ `Weekly` |
| POST | `/api/notifications/preferences/email-code` | ผู้ล็อกอิน | ส่งรหัสยืนยันอีเมลอีกครั้ง (นาทีละครั้ง) |
| POST | `/api/notifications/preferences/confirm-email` | ผู้ล็อกอิน | ยืนยันอีเมลด้วยรหัสจากอีเมล |
| GET | `/api/notifications/push` | ผู้ล็อกอิน | คีย์สาธารณะสำหรับเปิดการแจ้งเตือนของอุปกรณ์ หรือ `null` |
| POST | `/api/notifications/push/subscribe` | ผู้ล็อกอิน | เปิดการแจ้งเตือนของอุปกรณ์ |
| POST | `/api/notifications/push/unsubscribe` | ผู้ล็อกอิน | ปิดการแจ้งเตือนของอุปกรณ์ |
| GET | `/api/admin/users` | HRAdmin | ดูผู้ใช้แบบแบ่งหน้า (กรองด้วย `q` และ `role` ได้) พร้อมโปรไฟล์ วันลา และผู้จัดการ |
| PATCH | `/api/admin/users/{id}/manager` | HRAdmin | เปลี่ยนหรือนำผู้จัดการของพนักงานออก |
| PATCH | `/api/admin/users/{id}/balance` | HRAdmin | ปรับวันลาพักร้อนและลาป่วยคงเหลือ และของประเภทที่เพิ่มเองด้วย `otherLeaveBalances` (ทีละ 0.5 วัน) |
| PATCH | `/api/admin/users/{id}/profile` | HRAdmin | แก้ไข `firstName`, `lastName`, `department` และ `employedSince` (วันเริ่มงาน) ของพนักงานหรือผู้จัดการ |
| PATCH | `/api/admin/users/{id}/role` | HRAdmin | เปลี่ยนพนักงานเป็น `Manager` หรือผู้จัดการเป็น `Employee` หากมีทีมต้องส่ง `replacementManagerUsername` |
| PATCH | `/api/admin/users/{id}/working-days` | HRAdmin | กำหนด `workingDays` ของพนักงานหรือผู้จัดการ เช่น `["Monday", "Tuesday"]` |
| PATCH | `/api/admin/users/{id}/last-working-day` | HRAdmin | กำหนดหรือลบ (`null`) วันทำงานวันสุดท้าย ยกเลิกหรือตัดใบลาหลังจากนั้น และบอกวันลาพักร้อนที่ใช้เกิน |
| POST | `/api/admin/users/{id}/reset-password` | HRAdmin | รีเซ็ตรหัสผ่านผู้ใช้และเพิกถอนทุกเซสชัน |
| POST | `/api/admin/users/{id}/two-factor/reset` | HRAdmin | ปิดการยืนยันสองขั้นตอนให้ผู้ใช้ที่ทำโทรศัพท์หาย |
| GET | `/api/admin/rollovers` | HRAdmin | ดูการยกยอดวันลาประจำปีที่ทำแล้ว |
| POST | `/api/admin/rollover/preview` | HRAdmin | ดูวันลาของทุกคนหลังยกยอดและรายการที่ขัดแย้ง โดยไม่เปลี่ยนข้อมูล |
| POST | `/api/admin/rollover` | HRAdmin | ยกยอดวันลาประจำปีโดยมีเพดาน (รันซ้ำได้ผลเดิม) ได้ `409 LEAVE_ALREADY_BOOKED` เมื่อมีคนจองเกินวันของปีใหม่ |
| GET | `/api/admin/reports/leave-requests.csv` | HRAdmin | ส่งออกใบลาตามตัวกรองเป็น CSV |
| GET | `/api/admin/reports/activity-logs.csv` | HRAdmin | ส่งออกประวัติกิจกรรมตามตัวกรองเป็น CSV |
| GET | `/api/admin/analytics/summary?year=` | HRAdmin, Manager | สรุปการลาทั้งปีตามเดือน แผนก ประเภท และเวลาอนุมัติเฉลี่ย ผู้จัดการเห็นเฉพาะทีมของตน |
| GET | `/api/admin/login-history` | HRAdmin | ดูประวัติการเข้าสู่ระบบ (สำเร็จ รหัสผิด ถูกล็อก) |
| GET | `/api/admin/invitations` | HRAdmin | ดูรายการรหัสเชิญ |
| POST | `/api/admin/invitations` | HRAdmin | สร้างรหัสเชิญแบบใช้ครั้งเดียวและมีวันหมดอายุ |
| POST | `/api/admin/invitations/import?checkOnly=&expiresInDays=` | HRAdmin | ตรวจไฟล์ `.csv` ของรายชื่อคนและสร้างคำเชิญให้ทุกคน หากมีบรรทัดผิดจะไม่สร้างเลย |
| DELETE | `/api/admin/invitations/{id}` | HRAdmin | เพิกถอนรหัสเชิญที่ยังไม่ได้ใช้ |
| GET | `/api/admin/activity-logs` | HRAdmin | ดูประวัติกิจกรรมเรียงจากใหม่สุด |
| GET | `/api/webhooks` | HRAdmin | ดูรายการ Webhook และผลการส่ง |
| POST | `/api/webhooks` | HRAdmin | เพิ่ม Webhook ด้วย `name` และ `url` และได้ `secret` ครั้งเดียว |
| POST | `/api/webhooks/{id}/test` | HRAdmin | ส่งข้อความทดสอบทันที ได้ `409 WEBHOOK_FAILED` พร้อมสาเหตุเมื่อไม่สำเร็จ |
| POST | `/api/webhooks/{id}/retry` | HRAdmin | ส่งข้อความที่เลิกส่งแล้วอีกครั้ง |
| DELETE | `/api/webhooks/{id}` | HRAdmin | ลบ Webhook พร้อมข้อความที่รอส่ง |
| GET | `/api/admin/api-keys` | HRAdmin | ดูคีย์สำหรับระบบอื่นและเวลาที่ใช้ล่าสุด |
| POST | `/api/admin/api-keys` | HRAdmin | เพิ่มคีย์ด้วย `name` และ `expiresOn` (ไม่บังคับ) และได้ `key` ครั้งเดียว |
| DELETE | `/api/admin/api-keys/{id}` | HRAdmin | ลบคีย์ ซึ่งหยุดทำงานทันที |
| GET | `/api/integration/leave?from=&to=&changedSince=` | ระบบอื่นที่มี `X-Api-Key` | การลาที่อนุมัติและยกเลิก เรียงตามเวลาที่เปลี่ยน |
| GET | `/api/failed-events` | HRAdmin | ดูอีเวนต์ที่ไม่ได้กลายเป็นการแจ้งเตือน |
| POST | `/api/failed-events/{id}/retry` | HRAdmin | ลองอีกครั้งทันที ได้ `409 EVENT_FAILED_AGAIN` เมื่อยังล้มเหลว |
| DELETE | `/api/failed-events/{id}` | HRAdmin | นำออกโดยไม่แจ้งเตือน |
| GET | `/api/activity-archives` | HRAdmin | ดูเดือนของประวัติกิจกรรมที่เก็บเป็นไฟล์ |
| GET | `/api/activity-archives/{id}` | HRAdmin | ดาวน์โหลดหนึ่งเดือนเป็น CSV |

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

- **การเข้าสู่ระบบด้วยบัญชีของบริษัททดสอบกับผู้ให้บริการจำลองเท่านั้น**: กรุณาลองกับการลงทะเบียนจริงของคุณที่ Microsoft หรือ Google ก่อนใช้งาน
- **HTTP ในเครื่องพัฒนา**: Docker Compose ใช้ HTTP สำหรับเครื่องนี้เท่านั้น หากใช้งานจริงให้ใช้ `frontend/nginx.tls.conf.template` พร้อมใบรับรอง ตั้ง `COOKIE_SECURE=true` และตั้ง `NGINX_TRUSTED_PROXY`
- **Alert ยังอยู่ในเครื่องนี้**: Alertmanager ส่งเข้า Mailpit ก่อนขึ้น Production ให้ตั้ง `ALERTMANAGER_CONFIG` ที่มีเซิร์ฟเวอร์อีเมล Slack หรือ PagerDuty จริง
- **ไฟล์แนบต้องใช้โฟลเดอร์ร่วมกัน**: Volume `attachments_data` ใช้ได้กับ Instance บนเครื่องเดียวกัน หากมีหลายเครื่องให้ใช้ S3 (`ATTACHMENTS_S3_*`) หรือโฟลเดอร์บนเครือข่ายที่ `ATTACHMENTS_DIR`
- **ข้อความใหม่ต้องมีภาษาไทย**: คำแปลข้อความของ API อยู่ใน `frontend/src/app/core/i18n.th.ts` และ `ThaiTextTests` จะไม่ผ่านเมื่อขาดคำแปล
- **การแจ้งเตือนบนโทรศัพท์ทดสอบกับบริการจำลองเท่านั้น**: กรุณาลองกับโทรศัพท์และเซิร์ฟเวอร์อีเมลจริงของคุณก่อนใช้งาน
