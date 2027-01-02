# LeaveManagement.API

ASP.NET Core 10 Web API for the Employee Leave Management System.

## Project

The API provides:

- JWT authentication with refresh-token rotation (refresh token in an HttpOnly cookie or the request body).
- Employee, manager, and HR admin leave request workflows, with cancelling approved leave.
- Forgotten passwords with an emailed link, and the sign-in with a company account (OpenID Connect).
- Manager assignment at registration through the optional `managerUsername` field.
- An HR admin activity log for submitted, changed, approved, and rejected leave requests.
- Leave events in Kafka through a transactional outbox.
- SignalR notifications at `/hubs/notifications`.
- PostgreSQL persistence through EF Core 10 and Npgsql.
- Health checks at `/health`, `/health/live`, and `/health/ready`.
- Built-in OpenAPI documentation at `/openapi/v1.json`.

See the root [README](../README.md) for the full endpoint list.

## Layout

| Folder | Contents |
| --- | --- |
| `LeaveManagement.API/` | The host: `Program.cs`, `Modules.cs`, OpenTelemetry and OpenAPI setup, `LeaveManagementDbContext` with the migrations of all modules |
| `Modules/LeaveManagement.Identity/` | Users, invitations, login, signed-in devices, tokens, forgotten passwords, company sign-in, keys for other systems |
| `Modules/LeaveManagement.Leave/` | Leave requests, balances, staff profiles, attachments, leave policy, leave types of HR, departments, days without leave, overtime, comments, drafts, leave for other systems, the download of the own data, delegations, calendar feed, analytics, activity log and its archive, `LeaveRequestExpiryService`, `LeaveRequestReminderService`, `LeaveMaintenanceService` (last working days, days that expire, old files), `LeaveEvent` |
| `Modules/LeaveManagement.Notifications/` | Notifications, `NotificationHub`, `LeaveEventConsumer`, dead letters, emails and push messages with `OutgoingMessageSender`, `SummaryEmailService`, webhooks and `WebhookSender`, `NotificationCleanupService` |
| `Modules/LeaveManagement.Admin/` | Overviews for HR admins |
| `Modules/LeaveManagement.Shared/` | `ApiResults`, paging, exception middleware, `SecretBox` (encryption), `TransactionRunner`, outbox and its publisher |
| `LeaveManagement.API.Tests/` | Tests of all modules and of their boundaries |

A module has an `...Module` class that registers it, an `...Model` class with its tables, endpoints, a service, repositories, `Domain/` with its entities, and `Contracts/` with everything other modules and clients may see. The root README explains the [rules between modules](../README.md#architecture).

## EF Core Migrations

`dotnet-ef` is pinned in the repository-root tool manifest (`dotnet-tools.json`). Restore it once from the repository root:

```bash
dotnet tool restore
```

Run migration commands from the `backend` directory. Use a new, descriptive migration name for each schema change:

```bash
dotnet ef migrations add <MigrationName> --project LeaveManagement.API --output-dir Data/Migrations
```

```bash
dotnet ef database update --project LeaveManagement.API
```

Existing migrations:

- `InitialCreate`
- `AddActivityLogs`
- `BackfillExistingLeaveRequestActivity`
- `ProtectLeaveBalances`
- `AddListIndexesAndFastRefreshTokens` (deletes the refresh tokens, so everyone logs in again once)
- `AddOutbox`
- `SplitIntoModules` (moves the tables into one schema per module)
- `MakeRoomForLongReasons`
- `AddTeamLeaveLimit`
- `SaveDaysOfLeaveRequests`
- `AddInvitationsPublicHolidaysAndUserPageIndex`
- `AddHalfDayRolloverAndNotificationPreferences`
- `AddPhase3EnterpriseFeatures`
- `AddEmailLanguageAndUserDeactivation`
- `AddLeaveCancellationRequest`
- `AddPasswordResetTokens`
- `AddRefreshTokenFamilies`
- `AddEmailConfirmation`
- `AddTwoFactor`
- `AddLeaveTypes`
- `AddLeaveYears` (splits the days of every request by year, gives managers a profile with leave days, and starts the balance history with what people have left)
- `AddDeparturesSessionsAndRetention` (gives everybody Monday to Friday as working days, and fills the annual days of the year from the balance history)
- `AddDepartmentsOvertimeAndCompanySignIn`
- `AddWebhooksDeadLettersAndArchives`
- `AddOutgoingMessagesPushDraftsAndApiKeys`

The API applies pending migrations automatically on startup in the `Development` and `Docker` environments only. Instances that start together do it one after the other.

## Configuration

Settings are read from environment variables. Docker Compose loads them from `.env`. When you run the API outside Docker, set them yourself or the code falls back to its development defaults.

- `POSTGRES_DB`
- `POSTGRES_USER`
- `POSTGRES_PASSWORD`
- `POSTGRES_HOST` (default `localhost`; ignored in the `Docker` environment)
- `POSTGRES_PORT` (ignored in the `Docker` environment, which always uses host `postgres` on port `5432`)
- `JWT_SECRET`
- `JWT_ISSUER`
- `JWT_AUDIENCE`
- `JWT_EXPIRY_MINUTES`
- `REFRESH_TOKEN_EXPIRY_DAYS`
- `TWO_FACTOR_KEY` (optional)
- `JWT_SECRET_PREVIOUS` (optional: the key before a change, whose tokens are still accepted)
- `WEBHOOK_ALLOWED_HOSTS` (optional: internal hosts that webhooks may call)
- `PUSH_PRIVATE_KEY`, `PUSH_CONTACT`, `PUSH_EXTRA_HOSTS` (optional: notifications while the app is closed)
- `SUMMARY_EMAIL_HOUR` (default `1`, in UTC)
- `OIDC_AUTHORITY`, `OIDC_CLIENT_ID`, `OIDC_CLIENT_SECRET`, `OIDC_NAME` (optional: the sign-in with a company account)
- `LOGIN_HISTORY_RETENTION_DAYS`
- `LEAVE_REQUEST_EXPIRE_DAYS`
- `POSTGRES_MAX_POOL_SIZE` (default `40`)
- `REDIS_CONNECTION` (default empty: one instance alone; with several, live notifications need it)
- `KAFKA_BOOTSTRAP_SERVERS` (default `localhost:9095`, the Kafka of Docker Compose; without Kafka the API works, but notifications wait)
- `ATTACHMENTS_DIR` (default: a folder in the temporary files; all instances need the same one)
- `ATTACHMENTS_S3_BUCKET` (default empty: the folder above; the other `ATTACHMENTS_S3_*` are in the root README)
- `SMTP_HOST`, `SMTP_PORT`, `SMTP_FROM` (the mail server of the notifications and reset links by email)
- `APP_BASE_URL` (the address of the app; without it no reset links are sent, and there is no company sign-in)
- `COOKIE_SECURE` (default `true` in Production only)
- `OBSERVABILITY_ENABLED`
- `OTLP_TRACES_ENDPOINT` (default `http://localhost:4319/v1/traces`)
- `OTLP_METRICS_ENDPOINT` (default `http://localhost:9190/api/v1/otlp/v1/metrics`)

## Tests

```bash
dotnet test ../LeaveManagement.slnx
```

`LeaveManagement.API.Tests` uses xUnit, Moq, and `WebApplicationFactory`. Tests run in the `Testing` environment against PostgreSQL 16, for the way of the events Kafka, and for the attachments an S3 server, in containers that Testcontainers starts, so Docker must be running.

## Default Admin

The database seed creates one HR admin user:

- Username: `hradmin`
- Password: `Admin@123`
