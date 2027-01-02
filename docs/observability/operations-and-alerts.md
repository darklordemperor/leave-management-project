# Observability & Alerts Runbook

[README](../../README.md#observability) · [OpenTelemetry, Prometheus, and Jaeger](../concepts/opentelemetry-prometheus-jaeger.md)

Observability is **configured and optional**. Enable it in `.env` before running `docker compose up --build`:

```text
OBSERVABILITY_ENABLED=true
COMPOSE_PROFILES=monitoring
```

## Local Endpoints (Loopback Only)

| Tool | URL | Notes |
| --- | --- | --- |
| Grafana | `http://localhost:3301` | Anonymous read-only Viewer; opens `docker/grafana/dashboards/health.json` by default. |
| Prometheus & Alerts | `http://localhost:9190/alerts` | Receives OTLP metrics from the API every 15 s and scrapes `postgres-exporter` (:9187) and `kafka-exporter` (:9308). |
| Jaeger | `http://localhost:16687` | Receives OTLP traces (HTTP → SQL → Outbox → Kafka → Notification). |

## Custom Application Metrics

| Metric | Type | Module | Purpose |
| --- | --- | --- | --- |
| `leave.operations` | Counter | `Leave` | Leave request operations by `operation` (`create`, `update`, `cancel`, `approve`, `reject`, `expire`) and `result`. |
| `leave.expiry.failures` | Observable Counter | `Leave` | Hourly expiry job runs that threw an error (starts at `0`). |
| `leave.maintenance.failures` | Observable Counter | `Leave` | Hourly maintenance steps that threw an error (starts at `0`). |
| `leave.transaction.retries` | Observable Counter | `Shared` | Transactions retried after a deadlock or transient DB failure (starts at `0`). |
| `leave.outbox.pending` | Observable Gauge | `Shared` | Unpublished rows currently waiting in `messaging."OutboxEvents"`. |
| `leave.outbox.oldest.age` | Observable Gauge (s) | `Shared` | Age in seconds of the oldest unpublished outbox row (grows even if publisher hangs). |
| `leave.events.dead_lettered` | Observable Counter | `Notifications` | Events moved to the dead letters (starts at `0`). |
| `leave.webhooks.failures` | Observable Counter | `Notifications` | Messages to other systems that were given up after six attempts (starts at `0`). |
| `leave.notifications.email.delay` | Gauge | `Notifications` | Seconds since the oldest email that failed at least once was written. `0` when none waits. |
| `leave_backup_last_success_timestamp_seconds`, `leave_backup_changes_saved_timestamp_seconds`, `leave_backup_last_size_bytes` | Gauge | Service `backup` | When the last daily backup was complete, until when all changes are saved, and the size. They come through a file that `node-exporter` reads. |

## Prometheus Alert Rules Catalog

Defined in [docker/prometheus/alerts.yml](../../docker/prometheus/alerts.yml) and unit-tested in [docker/prometheus/alerts.test.yml](../../docker/prometheus/alerts.test.yml).

| Group | Alert | Trigger Condition | `for` | Operator Action |
| --- | --- | --- | --- | --- |
| `leave-management` | `ApiSilent` | No `dotnet_process_memory_working_set_bytes` for 2m | — | Check `docker compose ps` and `docker compose logs backend`. |
| `leave-management` | `ServerErrors` | 5xx rate > 0.1/s over 5m | `2m` | Inspect API logs for `Unhandled API exception.` and Jaeger error spans. |
| `leave-management` | `SlowAnswers` | p95 route duration > 1s (excluding `/hubs/*`) | `5m` | Check `docker compose logs postgres` for >500ms queries or lock waits. |
| `leave-management` | `ExpiryJobFailing` | `leave_expiry_failures_total` increased in 2h | — | Inspect `LeaveRequestExpiryService` errors in API logs. |
| `leave-management` | `MaintenanceJobFailing` | `leave_maintenance_failures_total` increased in 2h | — | Inspect `LeaveMaintenanceService` errors in API logs: accounts may stay open after the last working day. |
| `postgres` | `PostgresDown` | `up{job="postgres"} == 0` or `pg_up == 0` | `1m` | Check PostgreSQL container health and disk space. |
| `postgres` | `Deadlocks` | `pg_stat_database_deadlocks` increased in 15m | — | Check `docker compose logs postgres` (`log_lock_waits=on`) for lock-order violations. |
| `postgres` | `ConnectionsUsedUp` | Active connections > 80% of `max_connections` | `5m` | Check `BACKEND_REPLICAS * POSTGRES_MAX_POOL_SIZE` against PostgreSQL `max_connections` (100). |
| `events` | `KafkaDown` | `up{job="kafka"} == 0` | `2m` | Check Kafka container; API writes continue safely in `OutboxEvents`. |
| `events` | `OutboxStuck` | `leave_outbox_oldest_age_seconds > 60` | `1m` | Verify Kafka reachability and `OutboxPublisher` logs. |
| `events` | `NotificationsLate` | `kafka_consumergroup_lag{consumergroup="leave-notifications"} > 0` | `5m` | Check `LeaveEventConsumer` logs for DB outages or retries. |
| `events` | `DeadLetters` | `leave_events_dead_lettered_total` increased in 1h | — | Read the reason in the admin area under "Notifications that failed", fix the cause, and try again there. |
| `events` | `EmailDeliveryFailing` | `leave_notifications_email_failures_total` increased in 1h | — | An email was given up: too old, or refused. Search the API logs for `Gave up Email`, and check `SMTP_*`. |
| `events` | `EmailsDelayed` | `leave_notifications_email_delay_seconds > 900` | `1m` | Is the mail server reachable? Nothing is lost yet: the emails go out when it is back. |
| `events` | `WebhookDeliveryFailing` | `leave_webhooks_failures_total` increased in 1h | — | Read the reason in the admin area under the webhooks, and send the messages again once the other system works. |
| `server` | `DiskAlmostFull` | Less than 10% of a disk free | `10m` | `docker system df`; delete old images with `docker image prune`, or make the disk bigger. |
| `server` | `MemoryLow` | Less than 10% of the memory available | `10m` | `docker stats`; lower the limits in `.env`, or stop the profile `monitoring`. |
| `server` | `BackupOld` | Last daily backup older than 26h, or never | `1h` | `docker compose logs backup`. Needs the profile `backup`. |
| `server` | `BackupOfChangesLate` | Changes of the database not saved for 15m | `5m` | `docker compose logs backup`: is S3 reachable, and the key still good? |
| `server` | `CertificateExpires` | Certificate of Nginx expires in under 14 days | `10m` | Renew it, and start Nginx again: `docker compose restart frontend`. |

## Safe Validation Commands

Test all Prometheus alert rules offline with `promtool`:

```bash
docker run --rm -v "${PWD}/docker/prometheus:/rules:ro" --entrypoint promtool prom/prometheus:v3.2.1 test rules /rules/alerts.test.yml
```

Inspect slow queries (>500 ms) and lock waits (>1 s) logged by PostgreSQL:

```bash
docker compose logs postgres
```

> [!NOTE]
> Alertmanager (`http://localhost:9093`) sends alerts by email: `critical` ones after 10 seconds and again every hour, others after 30 seconds and again every 4 hours. By default they only go to Mailpit (`http://localhost:8025`). For real receivers copy `docker/alertmanager/alertmanager.yml` to a place outside of Git, change `smtp_smarthost` and the receivers (or add `slack_configs` or `pagerduty_configs`), and set `ALERTMANAGER_CONFIG` in `.env` to its path. Check a configuration with `amtool check-config`.
