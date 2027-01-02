# คู่มือปฏิบัติการ Observability และ Alerts (Observability & Alerts Runbook)

[README](../../../README.th.md#การสังเกตการณ์ระบบ-observability) · [OpenTelemetry, Prometheus และ Jaeger](../concepts/opentelemetry-prometheus-jaeger.md)

ระบบ Observability เป็น **ฟีเจอร์เสริมแบบเปิดใช้งานเมื่อต้องการ (Configured & Optional)** เปิดใช้โดยเพิ่มค่าต่อไปนี้ใน `.env` ก่อนรัน `docker compose up --build`:

```text
OBSERVABILITY_ENABLED=true
COMPOSE_PROFILES=monitoring
```

## ช่องทางเข้าถึงบนเครื่อง (Loopback Only)

| เครื่องมือ | URL | รายละเอียด |
| --- | --- | --- |
| Grafana | `http://localhost:3301` | สิทธิ์ Viewer แบบ Anonymous เปิดแดชบอร์ด `docker/grafana/dashboards/health.json` อัตโนมัติ |
| Prometheus & Alerts | `http://localhost:9190/alerts` | รับเมตริก OTLP จาก API ทุก 15 วินาที และ Scrape `postgres-exporter` (:9187) กับ `kafka-exporter` (:9308) |
| Jaeger | `http://localhost:16687` | รับ Trace ผ่าน OTLP (HTTP → SQL → Outbox → Kafka → Notification) |

## เมตริกเฉพาะแอปพลิเคชัน (Custom Metrics)

| เมตริก | ชนิด | โมดูล | วัตถุประสงค์ |
| --- | --- | --- | --- |
| `leave.operations` | Counter | `Leave` | นับผลลัพธ์ของคำสั่งใบลาตาม `operation` (`create`, `update`, `cancel`, `approve`, `reject`, `expire`) และ `result` |
| `leave.expiry.failures` | Observable Counter | `Leave` | จำนวนรอบที่งานหมดอายุใบลาเกิดข้อผิดพลาด (เริ่มต้นที่ `0`) |
| `leave.maintenance.failures` | Observable Counter | `Leave` | จำนวนขั้นตอนของงานดูแลรายชั่วโมงที่เกิดข้อผิดพลาด (เริ่มต้นที่ `0`) |
| `leave.transaction.retries` | Observable Counter | `Shared` | จำนวน Transaction ที่ต้องรันซ้ำหลังเกิด Deadlock หรือการเชื่อมต่อหลุด (เริ่มต้นที่ `0`) |
| `leave.outbox.pending` | Observable Gauge | `Shared` | จำนวนแถวที่ยังไม่ได้ส่งเข้า Kafka ใน `messaging."OutboxEvents"` |
| `leave.outbox.oldest.age` | Observable Gauge (s) | `Shared` | อายุ (วินาที) ของแถวเก่าสุดใน Outbox ที่รอส่ง (เพิ่มขึ้นแม้ Publisher ค้าง) |
| `leave.events.dead_lettered` | Observable Counter | `Notifications` | จำนวนอีเวนต์ที่ถูกส่งไป `leave-events.notifications.dlt` (เริ่มต้นที่ `0`) |
| `leave.webhooks.failures` | Observable Counter | `Notifications` | จำนวนข้อความถึงระบบอื่นที่เลิกส่งหลังลอง 6 ครั้ง (เริ่มต้นที่ `0`) |
| `leave_backup_last_success_timestamp_seconds`, `leave_backup_changes_saved_timestamp_seconds`, `leave_backup_last_size_bytes` | Gauge | บริการ `backup` | เวลาที่สำรองรายวันสำเร็จล่าสุด เวลาที่บันทึกการเปลี่ยนแปลงถึง และขนาด |

## รายการกฎ Prometheus Alerts

กำหนดไว้ใน [docker/prometheus/alerts.yml](../../../docker/prometheus/alerts.yml) และมีชุดทดสอบใน [docker/prometheus/alerts.test.yml](../../../docker/prometheus/alerts.test.yml)

| กลุ่ม | ชื่อ Alert | เงื่อนไขการแจ้งเตือน | `for` | แนวทางตรวจสอบเบื้องต้น |
| --- | --- | --- | --- | --- |
| `leave-management` | `ApiSilent` | ไม่มี `dotnet_process_memory_working_set_bytes` นาน 2 นาที | — | ตรวจ `docker compose ps` และ `docker compose logs backend` |
| `leave-management` | `ServerErrors` | อัตรา 5xx > 0.1/s ใน 5 นาที | `2m` | ตรวจ API Logs หา `Unhandled API exception.` และดู Span ที่ Error ใน Jaeger |
| `leave-management` | `SlowAnswers` | ค่า p95 ของ Route > 1 วินาที (ยกเว้น `/hubs/*`) | `5m` | ตรวจ `docker compose logs postgres` หาคิวรี >500ms หรือ Lock Waits |
| `leave-management` | `ExpiryJobFailing` | `leave_expiry_failures_total` เพิ่มขึ้นใน 2 ชั่วโมง | — | ตรวจ Error ของ `LeaveRequestExpiryService` ใน API Logs |
| `leave-management` | `MaintenanceJobFailing` | `leave_maintenance_failures_total` เพิ่มขึ้นใน 2 ชั่วโมง | — | ตรวจ Error ของ `LeaveMaintenanceService` ใน API Logs เพราะบัญชีอาจยังเปิดอยู่หลังวันทำงานวันสุดท้าย |
| `postgres` | `PostgresDown` | `up{job="postgres"} == 0` หรือ `pg_up == 0` | `1m` | ตรวจสถานะคอนเทนเนอร์ PostgreSQL และพื้นที่ดิสก์ |
| `postgres` | `Deadlocks` | `pg_stat_database_deadlocks` เพิ่มขึ้นใน 15 นาที | — | ตรวจ `docker compose logs postgres` (`log_lock_waits=on`) หาลำดับการล็อกที่ผิดกฎ |
| `postgres` | `ConnectionsUsedUp` | Connection ที่ใช้งาน > 80% ของ `max_connections` | `5m` | ตรวจ `BACKEND_REPLICAS * POSTGRES_MAX_POOL_SIZE` เทียบกับ `max_connections` (100) |
| `events` | `KafkaDown` | `up{job="kafka"} == 0` | `2m` | ตรวจคอนเทนเนอร์ Kafka; API ยังบันทึกใบลาลง `OutboxEvents` ได้ตามปกติ |
| `events` | `OutboxStuck` | `leave_outbox_oldest_age_seconds > 60` | `1m` | ตรวจการเชื่อมต่อ Kafka และ Log ของ `OutboxPublisher` |
| `events` | `NotificationsLate` | `kafka_consumergroup_lag{consumergroup="leave-notifications"} > 0` | `5m` | ตรวจ Log ของ `LeaveEventConsumer` ว่าติด Retry หรือ DB ล่มหรือไม่ |
| `events` | `DeadLetters` | `leave_events_dead_lettered_total` เพิ่มขึ้นใน 1 ชั่วโมง | — | อ่านสาเหตุในหน้าผู้ดูแลระบบใต้ "การแจ้งเตือนที่ล้มเหลว" แก้สาเหตุ แล้วลองอีกครั้งที่นั่น |
| `events` | `EmailDeliveryFailing` | `leave_notifications_email_failures_total` เพิ่มขึ้นใน 1 ชั่วโมง | — | มีอีเมลที่เลิกส่งแล้ว ค้นหา `Gave up Email` ใน Log ของ API และตรวจ `SMTP_*` |
| `events` | `EmailsDelayed` | `leave_notifications_email_delay_seconds > 900` | `1m` | ตรวจว่าเชื่อมต่อเซิร์ฟเวอร์อีเมลได้หรือไม่ อีเมลยังไม่หาย และจะส่งเมื่อกลับมาใช้ได้ |
| `events` | `WebhookDeliveryFailing` | `leave_webhooks_failures_total` เพิ่มขึ้นใน 1 ชั่วโมง | — | อ่านสาเหตุในหน้าผู้ดูแลระบบ แล้วส่งอีกครั้งเมื่อระบบอื่นใช้งานได้ |
| `server` | `DiskAlmostFull` | ดิสก์ว่างน้อยกว่า 10% | `10m` | ตรวจ `docker system df` แล้วลบอิมเมจเก่าหรือเพิ่มดิสก์ |
| `server` | `MemoryLow` | หน่วยความจำว่างน้อยกว่า 10% | `10m` | ตรวจ `docker stats` แล้วลดขีดจำกัดใน `.env` |
| `server` | `BackupOld` | สำรองรายวันล่าสุดเก่ากว่า 26 ชั่วโมงหรือไม่เคยมี | `1h` | ตรวจ `docker compose logs backup` |
| `server` | `BackupOfChangesLate` | ไม่ได้บันทึกการเปลี่ยนแปลงนาน 15 นาที | `5m` | ตรวจ `docker compose logs backup` ว่าติดต่อ S3 ได้หรือไม่ |
| `server` | `CertificateExpires` | ใบรับรองของ Nginx หมดอายุในไม่ถึง 14 วัน | `10m` | ต่ออายุแล้วรัน `docker compose restart frontend` |

## คำสั่งตรวจสอบที่ปลอดภัย

ทดสอบกฎ Alert ทั้งหมดแบบออฟไลน์ด้วย `promtool`:

```bash
docker run --rm -v "${PWD}/docker/prometheus:/rules:ro" --entrypoint promtool prom/prometheus:v3.2.1 test rules /rules/alerts.test.yml
```

ดูคิวรีช้า (>500 ms) และ Lock Waits (>1 วินาที) จาก PostgreSQL:

```bash
docker compose logs postgres
```

> [!NOTE]
> Alertmanager (`http://localhost:9093`) ส่ง Alert ทางอีเมล: ระดับ `critical` หลัง 10 วินาทีและซ้ำทุกชั่วโมง ระดับอื่นหลัง 30 วินาทีและซ้ำทุก 4 ชั่วโมง ค่าเริ่มต้นส่งเข้า Mailpit (`http://localhost:8025`) เท่านั้น หากต้องการผู้รับจริงให้คัดลอก `docker/alertmanager/alertmanager.yml` ไปไว้นอก Git แก้ `smtp_smarthost` และผู้รับ (หรือเพิ่ม `slack_configs` / `pagerduty_configs`) แล้วตั้ง `ALERTMANAGER_CONFIG` ใน `.env` เป็นพาธของไฟล์นั้น ตรวจไฟล์ได้ด้วย `amtool check-config`
