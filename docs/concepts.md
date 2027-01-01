# Guided Walkthrough & Concept Index

[Back to README](../README.md) · [ภาษาไทย (Thai)](th/concepts.md)

This guide follows three fictional teammates—**Suda** (Employee), **Somchai** (Manager), and **Nida** (HRAdmin)—through a complete leave request journey. Each step explains what the user sees, what happens across Angular 22, Nginx, ASP.NET Core 10, PostgreSQL 16, Kafka 3.9, and Redis 8, what can go wrong, and where the implementation lives.

---

## Architecture Overview

![System Architecture Visual](images/system-architecture-visual.jpg)

*Detailed vector diagrams:* [System Overview SVG](architecture/system-overview.svg) · [Backend Modular Monolith SVG](architecture/backend-architecture.svg) · [Frontend Angular 22 SVG](architecture/frontend-architecture.svg) · [PostgreSQL 4-Schema ERD SVG](architecture/database-erd.svg)

Every request enters through **Nginx 1.29** (`:4200`), which serves the Angular 22 app, enforces per-IP rate limits, and load-balances `/api`, `/hubs`, and `/openapi` across two stateless **ASP.NET Core 10** replicas. Inside each replica, five isolated modules (`Identity`, `Leave`, `Notifications`, `Admin`, `Shared`) share one PostgreSQL 16 database split into four schemas (`identity`, `leave`, `notifications`, `messaging`).

- Read more: [Modular Monolith](concepts/modular-monolith.md) · [Module Contracts and Boundaries](concepts/module-contracts-and-boundaries.md) · [Schema Ownership and Migrations](concepts/schema-ownership-and-migrations.md) · [Nginx Proxy and Rate Limiting](concepts/nginx-proxy-and-rate-limiting.md) · [Docker Compose and Multi-Stage Builds](concepts/docker-compose-and-multi-stage-builds.md)

---

## Step 1: Registration and Login

1. **Somchai** registers as a `Manager` via `/auth/register` (`POST /api/auth/register`). `AuthService` hashes his password with **BCrypt**, writes `identity."Users"`, notifies `Leave` via `INewUserHandler` to insert `leave."ManagerProfiles"` in the same commit, and issues a signed HS256 JWT (60 min) plus a 64-byte random refresh token stored as a **SHA-256** hash in `identity."RefreshTokens"` and returned in an `HttpOnly`, `SameSite=Strict` cookie.
2. **Suda** registers as an `Employee` with `managerUsername: "somchai"`. `AuthService` verifies Somchai exists as a manager and creates Suda's `leave."EmployeeProfiles"` row with the default days of the leave policy (**10 annual** and **5 sick**).
3. In the browser, `AuthStore` stores Suda's JWT in memory, `[appRoleVisible]` reveals the **My Leave** navigation link, and `NotificationStore` opens a direct WebSocket connection (`skipNegotiation: true`) to `/hubs/notifications?access_token=...`.
4. If Suda's access token expires while two API calls run simultaneously, `authInterceptor` catches `401` and shares **one** `AuthStore.refresh()` call so single-use token rotation succeeds cleanly.

- Read more: [Password Hashing and Registration](concepts/password-hashing-and-registration.md) · [JWT and Role Authorization](concepts/jwt-and-role-authorization.md) · [Refresh Token Rotation](concepts/refresh-token-rotation.md) · [API Envelope and Error Handling](concepts/api-envelope-and-error-handling.md) · [Angular Signals Stores](concepts/angular-signals-stores.md) · [Auth Interceptor and Refresh Sharing](concepts/auth-interceptor-and-refresh-sharing.md) · [Role Visibility and Routing](concepts/role-visibility-and-routing.md)

---

## Step 2: Submitting and Editing a Leave Request

![Leave Request Lifecycle and Team Limit](images/leave-lifecycle-visual.jpg)

1. Suda opens `/employee/leave`. `TeamStore.loadAvailability()` calls `GET /api/leave-availability` for the next 365 days, displaying her remaining days (`10 annual, 5 sick`) and graying out any date where her team is already at capacity.
2. Suda submits 3 days of `Annual` leave (`POST /api/leave-requests`). Inside `TransactionRunner.RunAsync`, `LeaveRequestService` locks Suda's `EmployeeProfile`, checks her SHA-256 `IdempotencyKey` and overlapping active requests, checks team availability, deducts 3 days (`10 → 7`) immediately, writes a `Pending` row with `ExpiresAt = now + 30d`, writes an `ActivityLog`, and stages a `LeaveEvent (Requested)` in `messaging."OutboxEvents"`.
3. If Suda double-clicks Submit, `LeaveRequestStore.submitting()` blocks the UI while the backend's partial unique index on `IdempotencyKey` guarantees at most one active request (`409 DUPLICATE_REQUEST`).
4. Before Somchai decides, Suda can edit the request (`PUT /api/leave-requests/{id}`) by sending its `version` (`xmin`), or cancel it via API (`PATCH /api/leave-requests/{id}/cancel`, which restores her 3 days).

- Read more: [Leave Request Lifecycle](concepts/leave-request-lifecycle.md) · [Idempotency and Overlap Protection](concepts/idempotency-and-overlap-protection.md) · [Optimistic UI and Date Filtering](concepts/optimistic-ui-and-date-filtering.md)

---

## Step 3: Team Leave Limit and Concurrency

![Concurrency Control and Transactional Outbox Pipeline](images/concurrency-outbox-visual.jpg)

1. Somchai sets his team's daily cap to `MaxAwayPerDay = 2` (`PUT /api/team/leave-limit`).
2. When Suda and two teammates submit `Annual` leave for the same Tuesday at the exact same millisecond, every write acquires locks in a **strict global order**: `EmployeeProfiles` → `ManagerProfiles` → `LeaveRequests`. Only one transaction at a time counts active teammates (`TeamCalendar.FirstFullDay`) and claims a slot; the third employee receives `409 TEAM_DAY_FULL` with the exact date.
3. `Sick` leave, and types that HR set not to count, bypass `LockTeamAsync` and never consume a team slot.
4. If PostgreSQL ever aborts a transaction for a deadlock (`40P01`), `TransactionRunner` clears EF Core's `ChangeTracker`, increments `leave.transaction.retries`, and retries up to 3 times.

- Read more: [Team Leave Limit](concepts/team-leave-limit.md) · [Pessimistic Locking and Deadlocks](concepts/pessimistic-locking-and-deadlocks.md)

---

## Step 4: Manager Review and Optimistic Versioning

1. Somchai opens `/manager/requests` (`GET /api/leave-requests?status=Pending`) and sees Suda's request (`version = 42`).
2. When Somchai clicks **Approve**, `LeaveRequestStore.approveOptimistic` immediately removes the row from his table and calls `PATCH /api/leave-requests/{id}/approve?version=42`.
3. If Suda edited her dates a second earlier (bumping PostgreSQL's `xmin` to `43`), `LeaveRequestService` rejects Somchai's approval with `409 CONCURRENT_MODIFICATION`, and the Angular store rolls back the row with `"Please refresh and retry"`.
4. If Somchai clicks **Reject**, `RejectDialogComponent` collects a 10–1000 character reason; the backend restores Suda's 3 annual days, records `LeaveRejected` in `ActivityLogs`, and adds a `Rejected` event to `OutboxEvents`.

- Read more: [Optimistic Concurrency with xmin](concepts/optimistic-concurrency-xmin.md) · [Optimistic UI and Date Filtering](concepts/optimistic-ui-and-date-filtering.md)

---

## Step 5: Asynchronous Events and Live Notifications

*Sequence diagram:* [Leave Approval & Live Notification Sequence SVG](architecture/business-sequence.svg)

1. As soon as Somchai's approval commits, `TransactionRunner` signals `OutboxSignal`. `OutboxPublisher` takes PostgreSQL advisory lock `7201001` (ensuring only one replica publishes at a time), publishes the `Approved` `LeaveEvent` to Kafka topic `leave-events` keyed by Suda's `EmployeeId` (with W3C `traceparent`), and sets `PublishedAt`.
2. Even if Kafka is temporarily offline, Somchai's approval still succeeded—events wait safely in `messaging."OutboxEvents"` and catch up automatically when Kafka returns.
3. `LeaveEventConsumer` (on either replica, group `leave-notifications`) reads the event, inserts a row into `notifications."Notifications"` using `Id = LeaveEvent.Id` with `ON CONFLICT ("Id") DO NOTHING` (deduplicating redeliveries), and pushes `ReceiveNotification` via SignalR.
4. Because Suda's WebSocket may be connected to the *other* API replica, the **Redis 8 SignalR Backplane** relays the push across replicas so Suda's notification bell increments live without a page refresh.
5. If a malformed message fails parsing (or fails 4 non-transient attempts), `LeaveEventConsumer` isolates it to `leave-events.notifications.dlt` with an `error` header so healthy notifications never stall.

- Read more: [Transactional Outbox](concepts/transactional-outbox.md) · [Kafka Consumer and Dead Letters](concepts/kafka-consumer-and-dead-letters.md) · [Idempotent Notifications](concepts/idempotent-notifications.md) · [SignalR and Redis Backplane](concepts/signalr-and-redis-backplane.md) · [Leave Event Contract](events/leave-events.md)

---

## Step 6: Background Expiration and HR Oversight

1. Every hour, `LeaveRequestExpiryService` scans batches of up to 100 employees with `Pending` requests past `ExpiresAt`, locks profiles and requests in sorted ID order, marks them `Expired`, restores balances, and writes `Expired` events to the outbox.
2. **Nida** (HRAdmin) opens `/admin/users` to inspect all users (`GET /api/admin/users`, combining `IUserDirectory` and `IStaffDirectory`) and scrolls through the audit feed (`GET /api/admin/activity-logs`).
3. Every paginated list (`/api/leave-requests`, `/api/notifications`, `/api/admin/activity-logs`) uses **Base64Url cursor pagination** backed by composite and partial indexes so late pages stay at ~0.1 ms even across 200,000 rows.

- Read more: [Background Expiry Job](concepts/background-expiry-job.md) · [Cursor Pagination](concepts/cursor-pagination.md) · [Indexes and Query Plans](concepts/indexes-and-query-plans.md)

---

## Step 7: Failure Handling, Observability, and Verification

- **Replica outage**: Nginx skips an unreachable backend within `300ms` (`proxy_next_upstream error timeout`), SignalR reconnects with backoff and reloads missed notifications, and Kafka rebalances partitions within ~10 seconds.
- **Monitoring**: Enabling `OBSERVABILITY_ENABLED=true` and `COMPOSE_PROFILES=monitoring` streams traces to Jaeger (`:16687`), pushes OTLP metrics to Prometheus (`:9190`) with 11 unit-tested alert rules, and populates Grafana (`:3301`).
- **Automated verification**: `dotnet test LeaveManagement.slnx` runs xUnit tests against real Testcontainers PostgreSQL 16 and Kafka 3.9, while `cd frontend && npm test` runs Vitest unit tests.

- Read more: [Health Checks and Failover](concepts/health-checks-and-failover.md) · [OpenTelemetry, Prometheus, and Jaeger](concepts/opentelemetry-prometheus-jaeger.md) · [Testcontainers and Architecture Tests](concepts/testcontainers-and-architecture-tests.md) · [Observability & Alerts Runbook](observability/operations-and-alerts.md)

---

## Complete Concept Guide Index (28 Guides)

### 1. Architecture & Boundaries
1. [Modular Monolith](concepts/modular-monolith.md) — Why split one ASP.NET Core API into five modules without running separate services?
2. [Module Contracts and Boundaries](concepts/module-contracts-and-boundaries.md) — What stops one module from reaching into another module's tables or internals?
3. [API Envelope and Error Handling](concepts/api-envelope-and-error-handling.md) — How does every endpoint return a predictable JSON shape even when an unhandled error occurs?

### 2. Authentication & Security
4. [Password Hashing and Registration](concepts/password-hashing-and-registration.md) — How does registration hash passwords with BCrypt and create staff profiles across modules in one transaction?
5. [JWT and Role Authorization](concepts/jwt-and-role-authorization.md) — How does the API verify who is calling and enforce HRAdmin, Manager, and Employee rules?
6. [Refresh Token Rotation](concepts/refresh-token-rotation.md) — How does the system rotate refresh tokens safely with SHA-256 hashes and HttpOnly cookies?

### 3. Leave Domain & Concurrency
7. [Leave Request Lifecycle](concepts/leave-request-lifecycle.md) — How does a leave request move from Pending to Approved, Rejected, Cancelled, or Expired while keeping balances accurate?
8. [Team Leave Limit](concepts/team-leave-limit.md) — How does a manager cap how many teammates can be away on the same day without blocking sick leave?
9. [Pessimistic Locking and Deadlocks](concepts/pessimistic-locking-and-deadlocks.md) — How do row locks, strict lock ordering, and automatic retries prevent double-spending leave days?
10. [Optimistic Concurrency with xmin](concepts/optimistic-concurrency-xmin.md) — How does PostgreSQL `xmin` stop a manager from approving a request the employee just edited?
11. [Idempotency and Overlap Protection](concepts/idempotency-and-overlap-protection.md) — What stops double-clicks or overlapping date ranges from creating duplicate active requests?
12. [Background Expiry Job](concepts/background-expiry-job.md) — How does `LeaveRequestExpiryService` expire stale requests across multiple replicas without restoring balances twice?

### 4. Database & Performance
13. [Schema Ownership and Migrations](concepts/schema-ownership-and-migrations.md) — How do four PostgreSQL schemas share one EF Core migration history and migrate safely across replicas?
14. [Cursor Pagination](concepts/cursor-pagination.md) — How does Base64Url keyset pagination keep late pages fast and prevent shifting rows?
15. [Indexes and Query Plans](concepts/indexes-and-query-plans.md) — How do partial and composite indexes cut query times from seconds to milliseconds?

### 5. Events & Realtime Notifications
16. [Transactional Outbox](concepts/transactional-outbox.md) — How can leave decisions succeed while Kafka is offline and publish in order once it returns?
17. [Kafka Consumer and Dead Letters](concepts/kafka-consumer-and-dead-letters.md) — How does `LeaveEventConsumer` retry transient errors and isolate poison messages to a dead-letter topic?
18. [Idempotent Notifications](concepts/idempotent-notifications.md) — What stops a redelivered Kafka event from creating a duplicate notification?
19. [SignalR and Redis Backplane](concepts/signalr-and-redis-backplane.md) — How does a live notification reach an employee connected to a different API replica?

### 6. Frontend (Angular 22)
20. [Angular Signals Stores](concepts/angular-signals-stores.md) — How do Angular 22 signal stores manage sessions, leave requests, team availability, and notifications?
21. [Auth Interceptor and Refresh Sharing](concepts/auth-interceptor-and-refresh-sharing.md) — How does the HTTP interceptor retry `401` responses while sharing a single refresh request?
22. [Role Visibility and Routing](concepts/role-visibility-and-routing.md) — How does the UI adapt navigation by role while relying on the API for enforcement?
23. [Optimistic UI and Date Filtering](concepts/optimistic-ui-and-date-filtering.md) — How does the frontend disable full team days in the date picker and roll back failed approvals?

### 7. Infrastructure & Reverse Proxy
24. [Nginx Proxy and Rate Limiting](concepts/nginx-proxy-and-rate-limiting.md) — How does Nginx serve the Angular SPA, load-balance API replicas, proxy WebSockets, and enforce rate limits?
25. [Docker Compose and Multi-Stage Builds](concepts/docker-compose-and-multi-stage-builds.md) — How do multi-stage Dockerfiles and Compose profiles run the stack with zero host API ports?
26. [Health Checks and Failover](concepts/health-checks-and-failover.md) — How do `/health`, `/health/live`, `/health/ready`, and Nginx `proxy_next_upstream` handle replica outages?

### 8. Observability & Testing
27. [OpenTelemetry, Prometheus, and Jaeger](concepts/opentelemetry-prometheus-jaeger.md) — How do OpenTelemetry, Prometheus alerts, Grafana, and Jaeger trace a request from HTTP through Kafka to SignalR?
28. [Testcontainers and Architecture Tests](concepts/testcontainers-and-architecture-tests.md) — How do xUnit, Testcontainers (PostgreSQL + Kafka), Vitest, and `ModuleBoundaryTests` verify real concurrency and boundaries?
