# Agent Instructions

Instructions for AI coding agents (Codex, Claude Code, Copilot, and others) working in this repository. `CLAUDE.md` imports this file, so this is the single source of truth. Edit rules here, not in `CLAUDE.md`.

## Project

Employee Leave Management System with three roles: HRAdmin, Manager, and Employee.

| Path | What it is |
| --- | --- |
| `backend/LeaveManagement.API/` | Host of the ASP.NET Core 10 Web API (C# 14, EF Core 10, Npgsql, built-in OpenAPI): startup and migrations, no business code |
| `backend/Modules/` | The modules `Identity` (users, roles, JWT/refresh, signed-in devices, HR invitations one by one or from a CSV file, lockout, login audit, forgotten passwords, sign-in with a company account, read-only keys for other systems), `Leave` (requests with `decimal(5,1)` half-day support, leave days per year with a history, working days per person, carried-over days that expire, last working days, deleting old files, cancelling approved leave, leave that HR enters, leave types that HR adds, a second approval by HR for long leave, more days by years of service and fewer for part-time staff, time off for overtime, departments, days without leave, comments, drafts, approved leave for other systems, a download of the own data, public holidays, team calendar + iCal, rollover with a preview, attachments, delegation, policies, analytics, expiry & SLA reminder jobs, old activity in files), `Notifications` (in-app + SignalR + emails and push messages that wait in the database until they are sent, summary emails, webhooks, retrying dead letters), `Admin` (paginated/searchable users, CSV exports, HR controls), and `Shared` (outbox, transactions, paging) |
| `backend/LeaveManagement.API.Tests/` | xUnit tests (459 tests) with `WebApplicationFactory` and Moq on real PostgreSQL, Kafka, and S3 from Testcontainers (`Testing` environment, needs Docker) |
| `frontend/` | Angular 22 client (lazy-loaded standalone components, Angular Material 3 with Light/Dark/System theme, TH/EN `I18nStore`, Signals, Vitest 219 tests, installable with an offline page and push messages, Playwright E2E in Chromium, Firefox, WebKit, and on a phone with accessibility checks in `frontend/e2e/`) |
| `docker-compose.yml` | PostgreSQL 16, Kafka, Redis, Mailpit, two API backends without a host port, and Nginx (`nginx.conf.template` / `nginx.tls.conf.template`) on port 4200; profile `s3` adds an S3 server for the attachments, profile `backup` encrypted backups to any minute, and profile `monitoring` adds Prometheus, Alertmanager, Grafana, Jaeger, Loki, and Alloy |
| `scripts/` | PostgreSQL query-plan benchmarks (`query-plans/`), automated `pg_dump`/restore drills the service for encrypted backups and its drill, and the move of attachments to S3 (`backup/`), updates of production without downtime (`deploy/`), k6 load tests (`load-tests/`), OpenAPI TypeScript generator (`openapi/`), and the key for push messages (`push/`) |
| `.github/workflows/ci.yml` | GitHub Actions CI running backend tests, frontend tests/build, Playwright against Docker Compose, OpenAPI generator check, `promtool` alert rule tests, the Alertmanager config check, and a security scan of both Docker images |
| `.github/workflows/release.yml` | A tag such as `v1.2.0` runs the CI, and then publishes images that `scripts/release/build-and-scan.sh` built and scanned |
| `.github/workflows/nightly-ops.yml` | Every night a backup with a restore drill, a restore to a point in time, and a k6 load test |
| `LeaveManagement.slnx` | Solution file |

Read `README.md` for the full endpoint list, state machine, and environment variables.

## Commands

```bash
docker compose up --build
```

```bash
dotnet test LeaveManagement.slnx
```

```bash
cd frontend && npm test
```

```bash
cd frontend && npm run build
```

```bash
cd frontend && npm run e2e
```

Migrations (run `dotnet tool restore` once from the repository root first, then run from `backend/`):

```bash
dotnet ef migrations add <MigrationName> --project LeaveManagement.API --output-dir Data/Migrations
```

## Architecture Rules

- Keep endpoint mappings thin. They should validate route-level concerns and delegate business behavior to services.
- Service layer orchestrates application behavior. Services call repositories and add events to the outbox. Only `NotificationService` creates notifications and sends them with SignalR, when an event comes back from Kafka.
- Use repository interfaces for database access. EF Core `DbContext` usage belongs in repositories, EF configuration, migrations, and startup migration code.
- Wrap API responses in `{ success: bool, data: T?, message: string?, code: string? }` using `ApiResults`.
- Use global exception handling middleware for unhandled exceptions and return the same response shape.
- This is a modular monolith: one API, one database. Do not split it into services.
- Put code into the module that owns the data. Each module has an `...Module` class, an `...Model` class with its tables, endpoints, service, repository interface and implementation, `Domain/`, and `Contracts/`.
- Everything outside of `Contracts/` is `internal`. Never make it public to use it elsewhere; add an interface or an event to `Contracts/` instead.
- A module reads and writes only its own schema: no foreign keys, joins, or SQL into another one. In raw SQL write the schema, such as `leave."LeaveRequests"`.
- Ask another module through an interface when the answer is needed at once, and use an event when it can come later. The allowed directions are in `ModuleBoundaryTests`; there must be no circle.
- Several instances of the API run at the same time. Keep nothing in memory that another request needs, and take a lock in the database for work that only one may do.
- The outside only reaches the API through `frontend/nginx.conf.template`. A new path outside of `/api`, `/hubs`, and `/openapi` needs a `location` there.
- `Shared` has no business rules. Do not move something there only because two modules need it.
- When adding or changing an endpoint, add `.WithSummary(...)` and `.WithDescription(...)` for OpenAPI and update the endpoint table in `README.md`.

## C# 14 Conventions

- Use primary constructors for services, repositories, endpoint-support classes, and middleware where appropriate.
- Prefer collection expressions for list and array initialization.
- Use the `field` keyword for property backing fields where it makes property validation clearer.

## EF Core 10 Rules

- Use native JSON column types for metadata added later.
- Background services must resolve scoped dependencies through `IServiceScopeFactory`.
- Never inject `DbContext` directly into singleton services.
- Run migrations automatically on startup only in the `Development` and `Docker` environments. Never in production.
- Change balances and leave request statuses only inside `ITransactionRunner.RunAsync`, after the `Lock...` methods of `ILeaveRequestRepository`. Lock employee profiles (by user id) first, then the manager profile of the team (`ITeamRepository`), then leave requests, always. The work may run twice, so send nothing from inside it.
- Lists that can grow return a `Page<T>` with a cursor (`PageRequest`, `PageCursor`), and have an index in the order of the list. Select only the columns the response needs, or use `AsNoTracking`. Check new queries with `scripts/query-plans/`.
- `AppDbContext` has the tables of all modules, so a transaction can span modules. A module gets its tables as extension properties, such as `LeaveTables`.
- Add a new migration for every schema change. Do not edit migrations that are already committed.
- During an update the version before still runs with the new schema, and an update can go back. So a migration must not break it: remove a column only in a later release than the code that used it.

## Event Rules

- Every change of a leave request adds a `LeaveEvent` with `IOutboxRepository.Add` in the same transaction. Never send to Kafka from a service.
- Never send an email or a push message from a request: add it with `OutgoingMessages` in the same transaction. A push message must not say who or what it is about.
- An event can arrive twice. Consumers must give the same result then, for example by using the event id as the key of what they create.
- Only add optional fields to `LeaveEvent`: older events may still be on their way. Leave out what others need not know, such as the reason of the employee.

## Observability Rules

- Count business results in the metrics class of the module, such as `LeaveMetrics`. Use an observable counter for rare failures, so it exists with 0 before the first one.
- A new alert in `docker/prometheus/alerts.yml` needs a case in `alerts.test.yml`, both quiet and firing.

## Container Rules

- A new service in `docker-compose.yml` needs `<<: *safe` and limits for memory and CPU, and `*always` in `docker-compose.prod.yml`. Add single rights with `cap_add` only when it does not start without them.
- The API cannot write into its own files. Everything that has to stay goes into the database or the attachment storage.

## General Rules

- Store all `DateTime` values as UTC.
- Use `DateOnly` for leave start and end dates.
- Angular code uses standalone components only. Do not introduce NgModules.
- Angular services and components should use the `inject()` function pattern.
- Show the name of a leave type with the pipe `leaveType`, not `t`: HR can add types, and their Thai names come from the API.
- Every visible frontend text needs Thai in `frontend/src/app/core/i18n.th.ts`: use the pipe `t`. When you change a message of the API, change it there and in `i18n.store.spec.ts` too; `ThaiTextTests` finds missing ones.
- Keep frontend shared state in signal-based stores under `frontend/src/app/core/`.
- Never commit real secrets. `.env` is git-ignored; only `.env.example` is tracked.

## Testing

- Add or update tests for every backend behavior change. Tests need Docker: `PostgresServer` starts one PostgreSQL container per run and gives every test class its own migrated database, so classes run in parallel. Endpoint tests use `LeaveApiFactory`, where events stay in the outbox; `EventDeliveryTests` runs them through a real Kafka; background service tests build the service directly. Do not use SQLite or the in-memory provider: they have no row locks.
- Run `dotnet test LeaveManagement.slnx` before finishing backend work, and `npm test` plus `npm run build` in `frontend/` before finishing frontend work.

## Keep Docs in Sync

When you change endpoints, environment variables, registration fields, roles, migrations, or versions, update `README.md`, `backend/README.md`, or `frontend/README.md` in the same change.
