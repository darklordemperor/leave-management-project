# Employee Leave Management System

🌐 **Language:** English | [ภาษาไทย (Thai)](README.th.md)

Full-stack Employee Leave Management System for submitting, reviewing, and tracking employee leave requests. The app speaks English and Thai.

## Project Overview

The system supports three roles:

- **HRAdmin** can view all leave requests, decide about people without a manager, enter leave for somebody, and use the admin area for user oversight.
- **Manager** can view requests from assigned team employees, approve pending requests, or reject them with a reason. Their own leave goes to HR.
- **Employee** can register, submit leave requests, cancel pending requests, ask to cancel approved ones, and receive realtime notifications when a request is approved, rejected, or expired.

Core workflow:

```text
Employee submits -> Manager approves/rejects -> Employee gets notification
```

## Tech Stack

| Area | Technology | Version |
| --- | --- | --- |
| Backend runtime | .NET SDK / ASP.NET Core | 10.0 LTS |
| Backend language | C# | 14 |
| ORM | EF Core | 10.0 |
| PostgreSQL provider | Npgsql.EntityFrameworkCore.PostgreSQL | 10.x |
| API docs | Microsoft.AspNetCore.OpenApi | 10.0 built-in OpenAPI |
| Auth | JWT access token + refresh token | ASP.NET Core authentication |
| Realtime | ASP.NET Core SignalR | 10.0 |
| Health checks | ASP.NET Core Health Checks, AspNetCore.HealthChecks.NpgSql, AspNetCore.HealthChecks.UI.Client | 9.0.0 |
| Password hashing | BCrypt.Net-Next | 4.2.0 |
| Frontend | Angular | 22 |
| UI | Angular Material / CDK | 22 |
| Frontend state | Angular Signals | 22 |
| SignalR client | @microsoft/signalr | 10.x |
| Frontend tests | Vitest + jsdom, Playwright | 4.x, 1.x |
| Node | Node.js | `node:26-alpine` builds the frontend image |
| Database | PostgreSQL | 16-alpine |
| Backend build image | mcr.microsoft.com/dotnet/sdk | 10.0 |
| Backend runtime image | mcr.microsoft.com/dotnet/aspnet | 10.0 |
| Events | Apache Kafka, Confluent.Kafka | 3.9, 2.16 |
| Entry point and load balancer | Nginx | `nginx:1.30-alpine` |
| Live notifications between backends | Redis | `redis:8-alpine` |
| Observability | OpenTelemetry, Prometheus, Alertmanager, Grafana, Jaeger, Loki | 1.22, 3.2, 0.28, 11.5, 2.20, 3.3 |
| Containers | Docker Compose | Latest Docker Desktop compatible |

## Architecture

![System Architecture Overview](docs/images/system-architecture-visual.jpg)

*Interactive & vector architecture diagrams:* [System Overview](docs/architecture/system-overview.svg) · [Backend Modular Monolith](docs/architecture/backend-architecture.svg) · [Frontend Angular 22](docs/architecture/frontend-architecture.svg) · [Database 4-Schema ERD](docs/architecture/database-erd.svg) · [Leave Approval Sequence](docs/architecture/business-sequence.svg)

```text
Browser
  |
  v
Nginx: the built Angular 22 app, rate limits, load balancer
  |
  | /api, /hubs, /openapi (HTTP Bearer JWT)
  v
ASP.NET Core 10 Web API, two instances <--Redis--> live notifications for each other's browsers
  |
  | EF Core 10 / Npgsql
  v
PostgreSQL 16 --outbox--> Kafka --> notification + SignalR (in the same API)
```

The backend is a **modular monolith**: one program and one database, but split into modules that cannot reach into each other.

| Module | Owns | Schema | May use |
| --- | --- | --- | --- |
| `Identity` | Users, passwords, tokens, keys for other systems | `identity` | - |
| `Leave` | Leave requests, balances and profiles of staff, activity log, expiry job | `leave` | `Identity` |
| `Notifications` | Notifications, SignalR hub, Kafka consumer, dead letters, emails, messages for phones, webhooks | `notifications` | `Leave` (only its events), `Identity` (only to check a password, and to send its reset links) |
| `Admin` | Nothing: combines what `Identity` and `Leave` tell | - | `Identity`, `Leave` |
| `Shared` | Transactions, outbox, API responses. No business rules | `messaging` | - |

- **Boundaries.** Each module is a project in `backend/Modules/`. Only its `Contracts` are public, so using anything else of another module does not compile. `ModuleBoundaryTests` checks who may use whom.
- **Data.** Every module has a schema of its own, without foreign keys or joins to the others.
- **Talking to each other.** Through an interface when the answer is needed at once (`IUserDirectory`, `IStaffDirectory`), or through an event when it can come later (`LeaveEvent`). At a registration `Identity` calls every `INewUserHandler`, and `Leave` adds the profile in the same transaction.
- **Host.** `LeaveManagement.API` only starts the modules (`Modules.cs`) and has the migrations.

The frontend keeps the access token in memory through Angular Signals. API calls use an HTTP interceptor that attaches the Bearer token and retries once through the refresh-token endpoint when a request returns `401`.

SignalR runs at `/hubs/notifications`. After login, the frontend connects to the hub (the access token is sent as the `access_token` query parameter) and the hub adds the connection to a group named after the authenticated user ID. Notifications are pushed with the `ReceiveNotification` event. [Events](#events) describes how a decision becomes a notification.

`LeaveRequestExpiryService` runs as an ASP.NET Core hosted background service. It periodically finds expired pending requests, marks them expired, restores balances, and saves an event for each.

## Getting Started

### Prerequisites

- Docker Desktop
- Node.js version supported by Angular CLI 22 (only needed to run the frontend outside Docker)
- .NET SDK 10 (only needed to run the backend or tests outside Docker)

### Run With Docker

```bash
cp .env.example .env
docker compose up --build
```

In the `Development` and `Docker` environments the API applies EF Core migrations automatically on startup. Everything goes through Nginx at `FRONTEND_PORT`; the API has no port of its own on the host.

### Run Tests

```bash
dotnet test LeaveManagement.slnx
```

```bash
cd frontend && npm test
```

The end-to-end tests run in Chromium, Firefox, and WebKit (the engine of Safari), and on a screen of the size of a phone. They need the running stack with higher limits in `.env`, because all of them come from one address (`LOGIN_RATE_LIMIT=600r/m`, `LOGIN_RATE_BURST=200`, `API_RATE_LIMIT=200r/s`, `API_RATE_BURST=500`), and the browsers, which you install once:

```bash
cd frontend && npx playwright install chromium firefox webkit
```

```bash
cd frontend && npm run e2e
```

Backend tests are xUnit integration tests that use `WebApplicationFactory` with the `Testing` environment. They need Docker: Testcontainers starts a PostgreSQL and a Kafka of its own, and the real migrations create the test databases. GitHub Actions (`.github/workflows/ci.yml`) runs all of these for every push and pull request, with the test coverage in its summary. The end-to-end tests also check every page against the accessibility rules of WCAG 2.1 AA, light and dark.

### URLs

| Service | URL |
| --- | --- |
| Frontend | http://localhost:4200 |
| API | http://localhost:4200/api |
| OpenAPI JSON | http://localhost:4200/openapi/v1.json |
| Emails (Mailpit catches all of them) | http://localhost:8025 |
| Health | only inside: `docker compose exec backend curl -s http://localhost:8080/health` |

## Default Credentials

| Role | Username | Password |
| --- | --- | --- |
| HRAdmin | `hradmin` | `Admin@123` |

In production (`docker-compose.prod.yml`) the first sign-in with this password asks for a new one.

## Running in Production

Production does not change the database by itself. Before the first start, run:

```bash
docker compose -f docker-compose.yml -f docker-compose.prod.yml run --build --rm backend --migrate
```

```bash
docker compose -f docker-compose.yml -f docker-compose.prod.yml up -d --build
```

The comments in `docker-compose.prod.yml` say what `.env` needs. The API refuses to start when `JWT_SECRET` or `POSTGRES_PASSWORD` is missing or is the one from this repository.

- **Restarts.** Everything starts again after a crash or a restart of the server.
- **Few rights.** The containers cannot get more rights than they start with, and have limits for memory and CPU. The API runs as a user without rights, and cannot change its own files. For volumes from before, `attachments-owner` gives it the attachments once.
- **Backups.** Turn on the [automatic backups](scripts/backup/README.md#automatic-backups): encrypted, in another place, and back to any minute.
- **Alerts.** With `monitoring` you hear about a full disk, little memory, an old backup, and a certificate that expires in two weeks, next to what the [API](#observability) has.

### Updates

Check out the tag of the new [release](#releases), and let the script do the rest:

```bash
git fetch --tags && git checkout v1.3.0
```

```bash
bash scripts/deploy/update.sh 1.3.0
```

It gets the images, makes a [backup](scripts/backup/README.md), changes the database, and then replaces one instance of the API at a time. An old one only stops when a new one is healthy. At the end it replaces Nginx, and for about a second nobody gets an answer. When a new instance does not start, the script goes back to the old version by itself. The database keeps the new migrations, so a migration must not break the version before it.

### Change JWT_SECRET

With a new key alone, everybody would be signed out for a moment. To avoid that:

1. In `.env`, copy `JWT_SECRET` to `JWT_SECRET_PREVIOUS`, and give `JWT_SECRET` a new value. When `TWO_FACTOR_KEY` is not set yet, set it to the **old** `JWT_SECRET`, which encrypted the secrets of the two-step sign-in until now.
2. Start the API again: `docker compose -f docker-compose.yml -f docker-compose.prod.yml up -d --no-build backend`.
3. After `JWT_EXPIRY_MINUTES`, remove `JWT_SECRET_PREVIOUS` and start it again.

When somebody stole the old key, skip `JWT_SECRET_PREVIOUS`: it would keep working for them.

### Releases

A tag such as `v1.2.0` starts `.github/workflows/release.yml`. It runs all tests, builds the images of the API and the frontend, refuses them when a known serious security problem has a fix, pushes them to `ghcr.io`, and creates the release on GitHub:

```bash
git tag v1.2.0
git push origin v1.2.0
```

A server then needs no build. The first time check out the tag, set `LEAVE_VERSION=1.2.0` in `.env`, and use `pull` and `up -d --no-build`, as the comments in `docker-compose.prod.yml` show. Later use the script for [updates](#updates). New packages on GitHub are private until you change that in their settings; until then the server has to run `docker login ghcr.io`. The images are for computers with an Intel or AMD processor. Check them like CI does, for every push:

```bash
bash scripts/release/build-and-scan.sh
```

### Sign in with a company account

People can sign in with Microsoft Entra ID, Google, or another provider with OpenID Connect, next to the password. Register the app with the provider as a web application, with the redirect address `APP_BASE_URL/api/auth/company/callback`, and set:

| Key | Microsoft | Google |
| --- | --- | --- |
| `OIDC_AUTHORITY` | `https://login.microsoftonline.com/<tenant id>/v2.0` | `https://accounts.google.com` |
| `OIDC_NAME` | `Microsoft` | `Google` |
| `OIDC_CLIENT_ID`, `OIDC_CLIENT_SECRET` | From the registration | From the registration |

- HR still invites everybody. People register with a password, and then connect the company account once in the account settings, with that password.
- The provider checks the second step, so the app does not ask for the code of its own two-step sign-in here.
- A new password disconnects the company account, in case somebody else connected theirs.
- Deactivated accounts cannot sign in this way either. When the provider does not answer, the password still works.

### Two-step sign-in

Every user can turn it on in the account settings, and HR admins and managers should. An HR admin turns it off for somebody who lost both the phone and the recovery codes. When that is the only HR admin, somebody with access to the database has to do it:

```sql
UPDATE identity."Users"
SET "TwoFactorSecret" = NULL, "TwoFactorEnabledAt" = NULL, "TwoFactorLastStep" = NULL
WHERE "Username" = 'hradmin';
```

## Registration Flow

Users register through `/api/auth/register` or the Angular registration page.

- `role` must be the one of the invitation: `Manager`, `Employee`, or `HRAdmin`. The first HR admin is the seeded account, which invites the others.
- `registerKey` must be a valid, unused, unexpired single-use invitation code created by an `HRAdmin` via `/api/admin/invitations`, or for many people at once from a CSV file via `/api/admin/invitations/import`. Each line is `name,role,manager username`, such as `Jane Doe,Employee,mina`. Every row is checked first, and with one wrong row nothing is created. HR admins are only invited one by one.
- `managerUsername` is optional and only used for employees (or pre-assigned by the invitation). When set, the employee is assigned to that manager; registration fails with `Manager username was not found.` if no manager has that username.
- `department` must be one of the [list of HR](#departments-and-days-without-leave), as soon as there is one. The registration page first checks the invitation code (`/api/auth/invitation`), and then asks only for what HR did not say.
- `password` needs 8 characters, and must not be easy to guess: no common password, and not the username. The same counts for every new password.
- New employees and managers start with the default days of the [leave policy](#leave-policy), or [part of them](#leave-days) during the year. `Personal` leave does not use a balance. HR can add [more leave types](#leave-types), with or without a balance.

## Leave Request State Machine

![Leave Request Lifecycle and Team Limit](docs/images/leave-lifecycle-visual.jpg)

```text
[Pending] --approve--> [Approved]
[Pending] --reject---> [Rejected]
[Pending] --cancel---> [Cancelled]
[Pending] --expired--> [Expired]  <- background job (LEAVE_REQUEST_EXPIRE_DAYS, default 30)
[Approved] --employee asks, manager agrees--> [Cancelled]
```

With the [second approval](#leave-policy), long leave stays `Pending` after the manager approved it (`managerApprovedAt`), until HR approves or rejects it.

Rejected, cancelled, and expired requests are terminal. Approved leave can only be cancelled:

- The employee asks with a reason, until the day before the leave starts (UTC). The leave stays approved until the manager, a delegate, or HR for people without a manager agrees.
- When the manager agrees, the days go back to the balance and the place in the team is free again. When the manager declines, nothing changes, and the employee may ask again.

## When People Change Role

HR admins make an employee a manager, or a manager an employee (`PATCH /api/admin/users/{id}/role`). Their leave days and requests stay.

- A new manager has no manager any more, so HR decides about their leave.
- A manager with a team needs an active manager as replacement, who takes over the team. Delegations from and to the manager are removed.
- The new role counts at once. HR admins cannot be changed into something else, and the last active one cannot be deactivated.

## When People Leave

HR sets the last working day (`PATCH /api/admin/users/{id}/last-working-day`), best as soon as it is known:

- Leave after that day is cancelled, and leave across it is shortened. Both give the days back and notify the person.
- Annual days of that year count for the months until then, rounded up to half a day. When more were used already, HR sees how many (`annualDaysTooMany`), and nothing is deducted.
- The account closes when the day is over (UTC). A manager can name who takes over the team; otherwise it has no manager and HR decides.
- Removing or moving the day calculates the annual days again, but cancelled leave does not come back.

To lock somebody out at once, HR admins deactivate the account (`PATCH /api/admin/users/{id}/status`):

- The user is locked out at once: every request checks the account, and the refresh tokens are revoked.
- Pending requests are cancelled. Approved leave stays as it is.
- A manager with a team needs an active manager as replacement, who takes over the team. Current and future delegations from and to the manager are removed.
- Activating the account again restores none of this.

## Forgotten Passwords

`/auth/forgot-password` sends a link to the email address in the account settings. It works once, for 30 minutes, and ends all sessions and a lockout.

- The answer is always the same, so nobody learns which usernames exist. A user gets at most one link in 2 minutes.
- People without an email address still ask an HR admin for a new password.
- Changing the email address needs the current password. Otherwise an open session would be enough to take over an account.
- The API needs `SMTP_HOST` and `APP_BASE_URL`. Otherwise it only logs a warning.

## Emails and Notifications on the Phone

Emails and messages for phones wait in the database until the mail server or the push service took them, encrypted with `TWO_FACTOR_KEY` (or `JWT_SECRET`).

- While the mail server is away they are tried again, after 10 seconds first and every hour later, until nobody needs them any more: a reset link after 30 minutes, other emails after a day at most. The alert `EmailsDelayed` tells when one waits for more than 15 minutes.
- One can arrive twice, when an instance stops right after sending it. After a change of the key, what waits is lost.
- **Summary emails.** Managers and HR can choose a daily or weekly email in the account settings, with what waits for them and who is away. It comes from Monday to Friday at `SUMMARY_EMAIL_HOUR` (UTC), the weekly one on Monday, and only to a confirmed address.

### Install the app

The browser menu installs the app on a phone or computer, like one from a store. Without a connection it says so instead of showing an error of the browser. It keeps no leave data on the device. Installing needs HTTPS, except on `localhost`.

### Notifications while the app is closed

Everybody can turn them on for each device in the account settings. They only say that something changed, never who or what, because anybody can read a locked screen, and they need no account at Google or Apple. Make a key once and put it into `.env`; without one the setting is not there:

```bash
node scripts/push/generate-key.mjs
```

- Keep the key: with another one, every device has to turn them on again.
- Set `PUSH_CONTACT` too, when `APP_BASE_URL` has no `https://`. The server must reach the push services of the browsers on the internet.
- On an iPhone or iPad (iOS 16.4 or newer) they only work after adding the app to the home screen.
- Signing out turns them off on this device. Another device that was signed out from afar still gets them, until somebody else signs in there, or its push service forgets it.

## Leave Days

A request takes its days from the balance when it is sent. Only the working days of the person count, Monday to Friday unless HR sets others (`PATCH /api/admin/users/{id}/working-days`), excluding public holidays configured by HR admins (`/api/public-holidays`), so Friday to Monday costs 2 days. The cost is saved with the request (`days`), and rejecting, cancelling, and expiring give back exactly that. Requests from before weekends were free keep what they cost, until the employee changes them.

- **Every year has its own days.** Leave from December to January takes the days of December from the old year and those of January from the new one, and days go back to the year that paid. Until the rollover a later year counts with the default days.
- **The rollover starts the new year.** It gives the days of the year, carries over what is left of annual leave up to the cap, and takes off what people booked ahead. It answers `409 LEAVE_ALREADY_BOOKED` with the names when somebody booked more than they would get.
- **Look at the rollover first.** `POST /api/admin/rollover/preview` shows the new days of everybody, the days that are lost, and who booked too much, without changing anything. The admin area always shows it before a rollover.
- **Days carried over are used first**, and can expire on a day that HR sets in the [leave policy](#leave-policy). Everybody who still has some gets a notification 30 days before. Leave takes them when it is asked for, also for days after that date. Days carried over before this rule existed do not expire.
- **Who joins during a year** gets annual days only for the months that are left, rounded up to half a day. HR can turn that off in the [leave policy](#leave-policy).
- **Other working days** count for new and changed requests. Existing ones keep their cost. Fewer days per year for part-time staff are a rule of the [leave policy](#leave-policy), off at first.
- **A new public holiday** on a day of booked leave gives the day back, and the person gets a notification. Removing a holiday takes nothing back.
- **The balance history** (`/leave/history`) says when and why days changed, and by whom. HR can open that of everybody.

## Who Decides

- A manager, or the delegate, decides about the team.
- HR decides about everybody without a manager, and so about the leave of the managers themselves. HR admins have no leave here.
- Several requests can be approved at once. Each one is checked on its own, so some can fail while the others are approved.
- HR can enter leave for somebody, such as an employee who called in sick. It is approved at once and ignores the notice and the limit of the team, but not the balance or other leave on the same days. Only HR can cancel it again, and the activity log says who entered it.

### Comments

The employee, the manager or delegate, and HR can write comments on a request (`/api/leave-requests/{id}/comments`), such as who takes over. The others get a notification without the text. Comments cannot be changed or deleted.

### Drafts

Employees and managers can save a request without sending it, and open, change, or delete it later. A draft can be incomplete, takes no days, and only its owner sees it. There can be 10 of them. Sending it deletes the draft.

### My data

Everybody can download a ZIP file in the account settings (`GET /api/my-data`) with the own profile, leave, balance history, overtime, comments, drafts, and files.

## Time Off for Overtime

Employees and managers ask for half a day or a day off for work on a free day or in the evening, up to 90 days afterwards (`POST /api/overtime-requests`). The manager decides, or HR without one.

- Approved days are a balance of their own, for the leave type `Compensatory`. They expire 90 days after the approval, or after what the [leave policy](#leave-policy) says.
- Leave takes the days that expire first. The last day of the leave counts, so a day that expires on Tuesday cannot pay for Wednesday.
- Cancelled or rejected leave gives the days back with their old date. The yearly rollover does not touch them.

## Departments and Days Without Leave

HR keeps the list of departments (`/api/departments`). The first department that HR adds also takes over the names that people have already, with upper and lower case as one. Until then everybody writes their own. A new name changes for everybody in the department, and only an empty one can be deleted.

HR can block days for everybody or one department (`/api/blocked-periods`), such as the end of the year:

- A request with a working day on them gets `409 LEAVE_BLOCKED` with the day and the reason. The form says so before it is sent.
- Sick leave, and types that take no place of the team limit, are always possible. HR can still enter leave.
- Leave from before stays as it is.

## Leave Limit of a Team

A manager can set how many people of the team may be away on the same day. Without a number there is no limit.

- A request takes its place at once, not only when it is approved. Rejecting, cancelling, and expiring free it again.
- A day that is full gives `409 TEAM_DAY_FULL` with the date. The form shows the full days of the next year in gray.
- Sick leave, and types that HR set so, are not limited and take no place. Employees without a manager, and leave that HR enters, have no limit.
- A new limit only affects new requests and changes. Who has a place keeps it.
- Days on which the person who asks does not work are never full, like for the balances.

## Leave Policy

HR admins set these rules in the admin area (`PUT /api/leave-policy`). They count from then on.

| Rule | Default | Effect |
| --- | --- | --- |
| Default annual and sick days | 10 and 5 | What somebody new starts with. Existing balances stay as they are |
| Annual days by month in the first year | On | Who joins in October gets 3 of 12 months, rounded up to half a day. Off gives all days at once |
| More annual days by years of service | None | Steps such as 1 more day after 3 years. Only the highest one that is reached on 1 January counts, from the next rollover on. HR can correct the first day of work |
| Fewer days for part-time staff | Off | Who works on 3 of 5 days gets 60% of the annual and sick days, rounded up to half a day, from the next rollover on |
| HR also approves leave from | 0 days (never) | From this many days on, leave also needs the approval of HR after the one of the manager |
| Time off for overtime expires after | 90 days | Counts from the approval. Days that somebody has already keep their date |
| Notice for annual leave | 0 days | A request that starts sooner is refused with `400 NOTICE_TOO_SHORT` |
| Sick leave needs a file from | 0 days (never) | From this many days on, a manager can only approve sick leave with an attachment, otherwise `409 ATTACHMENT_REQUIRED`. Employees can send the request at once and add the file later |
| Days carried over expire on | Never | A day of the year such as `03-31`. What is left of last year is gone after it. When the day is over already, it counts from next year |
| Keep attachments for | 0 months (forever) | Files of leave that ended longer ago are deleted, and **cannot be restored**. The request itself stays |
| Keep notifications for | 0 months (forever) | Older notifications are deleted |
| Move the activity log to files after | 0 months (never) | Each older month becomes a CSV file next to the attachments, and its entries leave the list. HR downloads the files in the admin area |

## Leave Types

Annual, sick, personal, and compensatory leave are always there and follow the leave policy. HR admins add more in the admin area (`POST /api/leave-types`), such as study or maternity leave, each with its own rules:

| Rule | Effect |
| --- | --- |
| Days per year | Every employee gets the days at once, in a balance of its own. Empty means no balance, and that cannot change later |
| Notice, and needs a file from | Like the rules of the leave policy, for this type |
| Takes a place of the team limit | Off for leave that nobody can move, such as maternity leave |
| Employees can ask for it | Off hides the type. Requests that exist keep it, so types are never deleted |

- The English name is what requests, events, and CSV files have, so it cannot change. The Thai name can.
- New days per year count for new employees and from the next rollover on. HR admins change the balance of one employee like the others.
- The yearly rollover sets these balances back to the days per year. Only annual leave carries days over.

## Attachments

Employees add PDF, PNG, JPEG, or WebP files of up to 5 MB to their requests, for example a medical certificate. Managers and HR admins can open them. While a request is pending, the employee can delete them again.

The files are in the folder `ATTACHMENTS_DIR`, and every instance of the API needs the same one. Docker Compose gives them the volume `attachments_data`. `pg_dump` does not have the files: `scripts/backup/` saves both.

### Attachments in S3

With `ATTACHMENTS_S3_BUCKET` the files are in S3 instead, so instances can run on several computers. Any server with the S3 API should work. To try it here, remove the `#` before the `ATTACHMENTS_S3_*` lines in `.env`, choose your own keys, and start the [Versity S3 Gateway](https://github.com/versity/versitygw) too:

```bash
docker compose --profile s3 up --build
```

The API only looks in one place. [Move the files](scripts/backup/README.md#move-the-attachments-to-s3) you already have before you change it.

## Background Services

`LeaveRequestExpiryService` runs every 1 hour using `PeriodicTimer`.

For every leave request where `Status = Pending` and `ExpiresAt <= DateTime.UtcNow`, it:

- Sets the request status to `Expired`.
- Updates `UpdatedAt`.
- Restores the leave balance of the employee.
- Saves an `Expired` event, which becomes a `RequestExpired` notification.

The expiration window is controlled by `LEAVE_REQUEST_EXPIRE_DAYS`, which defaults to `30`. The window is stamped on each request as `ExpiresAt` when it is created, so changing the setting only affects new requests. The expiry notification reports the request's own window.

Submitting, changing, cancelling, expiring, approving, and rejecting a leave request—as well as what HR does (managers, balances, profiles, leave entered for somebody, the leave policy, leave types, and public holidays)—are recorded in the activity log, which HR admins can read through `/api/admin/activity-logs`.

`LeaveRequestReminderService` also runs every hour. It reminds the manager, or HR for people without one, once about a request that has waited for 48 hours, and once when it expires within 3 days.

`LeaveMaintenanceService` runs every hour too. It closes the accounts of people whose last working day is over, reminds about carried-over days that expire and takes them away afterwards, does the latter for time off for overtime too, and deletes attachments that are older than the policy allows, and moves old months of the activity log to files. `NotificationCleanupService` deletes old notifications, and webhook messages that are done for 30 days, once a day. `WebhookSender` sends the messages of the [webhooks](#webhooks), and `OutgoingMessageSender` the [emails and messages for phones](#emails-and-notifications-on-the-phone). `PasswordResetWorker` writes the reset links, and `SummaryEmailService` the summary emails.

## Concurrency

![Concurrency Control and Transactional Outbox Pipeline](docs/images/concurrency-outbox-visual.jpg)

Many people can use the same data at the same time without spending a leave day twice:

- **Row locks.** Every operation that changes a balance or a status locks the employee's profile row first and the leave request second (`SELECT ... FOR UPDATE`), and checks the rules only after that.
- **Places of a team.** With a limit, the row of the manager is locked between the two, so only one request at a time can count the places of a team and take one.
- **No deadlocks.** Everyone locks in this order, and the expiry job locks its rows sorted by id. If PostgreSQL still ends a transaction because of a deadlock, `TransactionRunner` runs it again.
- **Versions.** Every leave request has a `version` (PostgreSQL's `xmin`). A change, and optionally a decision, sends back the version it is based on and gets `409 CONCURRENT_MODIFICATION` when someone was faster.
- **The database as the last line.** Balances cannot go below 0, and a unique index allows one active request per employee, leave type, and period. Cancelled and expired requests do not count.

`LeaveRequestConcurrencyTests` and `TeamLeaveLimitTests` run these races against a real PostgreSQL.

## Events

Every change of a leave request is also an event in the Kafka topic `leave-events`: `Requested`, `Updated`, `Cancelled`, `Approved`, `Rejected`, `Expired`, `CancellationRequested`, `CancellationApproved`, or `CancellationDeclined`. All but the first three become a notification: `CancellationRequested` for the manager, and the others for the employee. There are more for the second approval, comments, and overtime: see the [event contract](docs/events/leave-events.md).

```text
transaction: leave request + balance + activity log + row in OutboxEvents
  -> OutboxPublisher sends the row to Kafka, usually within milliseconds
  -> LeaveEventConsumer saves the notification
  -> SignalR shows it to the employee, or the manager
```

- **Nothing gets lost.** The event is saved in the same transaction as the change. While Kafka is down the API keeps working, and the events wait in the table `messaging."OutboxEvents"`.
- **Nothing arrives twice.** Kafka may deliver an event again. The notification has the id of the event, so the second one is skipped.
- **In order.** The employee is the key, so the events of one employee stay in order. Only one instance of the API publishes at a time.
- **Dead letters.** An event that fails four times goes to the table `notifications."DeadLetters"` and the topic `leave-events.notifications.dlt`, with the reason, and the next ones go on. While the database is away the consumer waits instead.
- **Clean up.** Events are deleted from the outbox seven days after Kafka got them.

HR admins see them in the admin area under "Notifications that failed", and try them again there when the cause is fixed. The topic keeps a copy (stop with Ctrl+C):

```bash
docker exec leave-management-kafka /opt/kafka/bin/kafka-console-consumer.sh --bootstrap-server localhost:29092 --topic leave-events.notifications.dlt --from-beginning --property print.headers=true
```

### Webhooks

Other systems, such as payroll, can get a message when leave is approved, changed, or cancelled. HR adds their address in the admin area:

```json
{
  "id": "019b54f0-8a1c-7c4d-9b2e-112233445566",
  "type": "leave.approved",
  "occurredAt": "2027-01-02T04:00:00Z",
  "leaveRequestId": "22222222-2222-2222-2222-222222222222",
  "employeeId": "33333333-3333-3333-3333-333333333333",
  "employeeUsername": "eli.employee",
  "leaveType": "Annual",
  "startDate": "2027-03-10",
  "endDate": "2027-03-12",
  "days": 3
}
```

- The types are `leave.approved`, `leave.changed`, `leave.cancelled`, and `test`. The reason of the employee is never in there, but the type can be `Sick`: only add systems that may know this.
- **Check the signature.** The header `X-Leave-Signature` is `sha256=` and the HMAC-SHA256 of `<X-Leave-Timestamp>.<body>` in hex, with the secret exactly as it was shown. Refuse a timestamp that is older than a few minutes.
- Answer with `2xx` within 10 seconds. Otherwise the message comes again after 1 minute, 10 minutes, 1 hour, 6 hours, and 24 hours. Then it is given up, and HR can send it again.
- A message can arrive twice, or after a later one. Use the `id` to notice the first, and `occurredAt` for the order.
- Addresses need `https` and must not be in the internal network, because the server calls them. Exceptions go into `WEBHOOK_ALLOWED_HOSTS`.

### Keys for other systems

A system that would rather ask than listen gets a key from HR, in the admin area under "System". With it, it can read approved and cancelled leave, and nothing else:

```bash
curl -H "X-Api-Key: <key>" "http://localhost:4200/api/integration/leave?from=2027-01-01&to=2027-01-31"
```

- The answer has who, when, the type, and the days, but never the reason or comments. The type can be `Sick`: only give a key to systems that may know this.
- Ask for the days `from` and `to`, or for what changed since `changedSince`. Then ask for a few minutes more than since the last time, because a change can appear a moment late. The `id` of a leave stays the same.
- HR sees the key once, and later only its first characters and when it was used last. It can have a last day, and stops working at once when HR deletes it. There can be 20.

## Several Backends

Docker Compose runs two instances of the API behind Nginx (`frontend/nginx.conf.template`). Change the number with `BACKEND_REPLICAS`.

- **Balancing.** Every request can go to any instance, because the session is in the token and everything else in the database.
- **An instance stops.** Nginx skips it after 0.3 seconds and sends the request to another one, unless the first may have started it already. Browsers connect their live notifications again by themselves and load what they missed.
- **Live notifications.** Each instance only knows the browsers connected to it, so they pass notifications on through Redis. Without Redis everything still works, but notifications only appear when the page loads them. Without `REDIS_CONNECTION` an instance works alone.
- **Background work.** The expiry job may run twice at the same time, only one instance publishes the outbox, and Kafka gives each event to one of them. When an instance dies, the others take over its events after about 10 seconds.
- **Migrations.** Instances that start together wait until the first one has migrated the database.

### Rate limits

Nginx counts for each address and answers `429 TOO_MANY_REQUESTS` with `Retry-After`. Login, registration, invitation codes, the start of the company sign-in, and forgotten passwords share a strict limit against guessing passwords.

People behind one router share an address, so raise the limits for a big office. On Docker Desktop, and behind another proxy, Nginx sees everyone with the same address; behind a proxy set `NGINX_TRUSTED_PROXY` and `NGINX_REAL_IP_HEADER`.

Local Docker Compose speaks HTTP, for this computer only. For anything else use `frontend/nginx.tls.conf.template` with your certificates, or a proxy with HTTPS in front, and set `COOKIE_SECURE=true`.

## Query Plans

`scripts/query-plans/` fills a throwaway database with 200,000 leave requests, notifications, activity logs, and balance changes, and shows how PostgreSQL runs the most frequent queries:

```bash
docker run -d --rm --name leave-plans -e POSTGRES_PASSWORD=plans -e POSTGRES_DB=plans -p 127.0.0.1:5455:5432 postgres:16-alpine
POSTGRES_PORT=5455 POSTGRES_DB=plans POSTGRES_USER=postgres POSTGRES_PASSWORD=plans dotnet ef database update --project backend/LeaveManagement.API
docker exec -i leave-plans psql -q -U postgres -d plans < scripts/query-plans/seed.sql
docker exec -i leave-plans psql -q -U postgres -d plans < scripts/query-plans/explain.sql
docker stop leave-plans
```

Measured on 2026-12-24, before and after the migration `AddListIndexesAndFastRefreshTokens`:

| What | Before | After |
| --- | --- | --- |
| Refresh a token | 7.5 s with 60 people logged in (BCrypt, one by one) | 12 ms with 5,000 (SHA-256 and an index) |
| All leave requests, for HR | 0.8 s, 75 MB | 6 ms, 8 kB per page |
| Activity log | 1.2 s, 55 MB | 6 ms, 6 kB per page |
| A late page of all requests (query only) | 23 ms, reads the whole table | 0.1 ms, index |
| Pending requests of a team (query only) | 11 ms, reads the whole table | 3.4 ms, index |
| Expired requests, for the job (query only) | 10 ms, reads the whole table | 0.1 ms, index |

Measured on 2027-01-02, with 200,000 webhook messages, before and after the migration `AddOutgoingMessagesPushDraftsAndApiKeys`:

| What | Before | After |
| --- | --- | --- |
| The list of webhooks (query only) | 750 ms, reads the whole table | 34 ms, index |
| Approved leave of a month for another system (query only) | - | 24-37 ms, reads the whole table: rare enough |
| Everything else that is new: waiting emails, summaries, drafts, keys | - | 10 ms or less |

## Observability

Metrics, traces, and alerts are optional. Set these in `.env`, then run `docker compose up --build` as usual:

```text
OBSERVABILITY_ENABLED=true
COMPOSE_PROFILES=monitoring
```

| What | URL |
| --- | --- |
| Grafana dashboard: requests, slow routes, results of leave operations, events, deadlocks, database | http://localhost:3301 |
| Prometheus and its alerts | http://localhost:9190/alerts |
| Alertmanager: what was sent, and silences | http://localhost:9093 |
| Mailpit: the emails of the alerts | http://localhost:8025 |
| Jaeger: the way of one request through the API, its SQL, and Kafka to the notification | http://localhost:16687 |

- The API sends its data with OpenTelemetry. `LeaveMetrics`, `NotificationMetrics`, and `SharedMetrics` add what the frameworks cannot know, such as `leave_operations_total` by operation and result.
- PostgreSQL logs queries slower than 500 ms and lock waits longer than a second: `docker compose logs postgres`.
- Alertmanager sends alerts by email, critical ones sooner and more often. Out of the box they only go to Mailpit. For real ones copy `docker/alertmanager/alertmanager.yml` to a place outside of Git, change the receivers, and set `ALERTMANAGER_CONFIG` to its path.
- The rules of the alerts in `docker/prometheus/alerts.yml` have tests:

```bash
docker run --rm -v "${PWD}/docker/prometheus:/rules:ro" --entrypoint promtool prom/prometheus:v3.2.1 test rules /rules/alerts.test.yml
```

## Health Check Endpoints

| Endpoint | Purpose | Dependency checks |
| --- | --- | --- |
| `GET /health` | Full service health, used by Docker | App + PostgreSQL |
| `GET /health/live` | Liveness check | App process only |
| `GET /health/ready` | Readiness check | Checks tagged `ready`, including PostgreSQL |

## Environment Variables

| Key | Description |
| --- | --- |
| `POSTGRES_DB` | PostgreSQL database name. |
| `POSTGRES_USER` | PostgreSQL username. |
| `POSTGRES_PASSWORD` | PostgreSQL password. |
| `POSTGRES_PORT` | Host port mapped to PostgreSQL container port `5432`. |
| `JWT_SECRET` | Secret used to sign JWT access tokens. Must be at least 32 characters, and in production not one of this repository. |
| `JWT_ISSUER` | JWT issuer claim value. |
| `JWT_AUDIENCE` | JWT audience claim value. |
| `JWT_EXPIRY_MINUTES` | Access token lifetime in minutes. |
| `TWO_FACTOR_KEY` | Optional. Encrypts the secrets of the two-step sign-in and of the webhooks, and the emails that wait; at least 32 characters. Without it `JWT_SECRET` does, and then a new `JWT_SECRET` also makes the codes of all apps and all webhooks invalid, and waiting emails are lost. |
| `JWT_SECRET_PREVIOUS` | Optional. The old key after a [change of `JWT_SECRET`](#change-jwt_secret), whose tokens are still accepted. Production then needs `TWO_FACTOR_KEY` too. |
| `WEBHOOK_ALLOWED_HOSTS` | Optional. Hosts that [webhooks](#webhooks) may call in the internal network and without https, separated by commas. |
| `PUSH_PRIVATE_KEY`, `PUSH_CONTACT`, `PUSH_EXTRA_HOSTS` | Optional [notifications while the app is closed](#notifications-while-the-app-is-closed): the key, an address for the push services (`mailto:` or `https://`, default `APP_BASE_URL`), and other push services than those of Chrome, Edge, Firefox, and Safari. |
| `SUMMARY_EMAIL_HOUR` | Optional hour (UTC) of the [summary emails](#emails-and-notifications-on-the-phone). Default `1`, which is 8 o'clock in Thailand. |
| `BACKUP_AGE_RECIPIENT`, `BACKUP_S3_BUCKET`, `BACKUP_S3_ENDPOINT`, `BACKUP_S3_REGION`, `BACKUP_S3_ACCESS_KEY`, `BACKUP_S3_SECRET_KEY`, `BACKUP_HOUR`, `BACKUP_RETENTION_DAYS` | For the profile `backup`: see [Automatic Backups](scripts/backup/README.md#automatic-backups). |
| `BACKEND_MEMORY`, `BACKEND_CPUS`, `POSTGRES_MEMORY`, `POSTGRES_CPUS`, `KAFKA_CPUS` | Optional limits of the containers. Defaults `1g` and `2` (the CPUs of Kafka also `2`). No limit can be above the number of CPUs of the server. |
| `OIDC_AUTHORITY`, `OIDC_CLIENT_ID`, `OIDC_CLIENT_SECRET`, `OIDC_NAME` | Optional [sign-in with a company account](#sign-in-with-a-company-account). Without the first three there is none. |
| `LEAVE_VERSION`, `IMAGE_PREFIX` | Optional, only for `docker-compose.prod.yml`: the [release](#releases) to run, such as `1.2.0`, and where its images are. |
| `REFRESH_TOKEN_EXPIRY_DAYS` | Refresh token lifetime in days. |
| `LOGIN_HISTORY_RETENTION_DAYS` | Days until login attempts are deleted. Default `365`, and `0` keeps them forever. |
| `FRONTEND_PORT` | Host port of Nginx, the only way in for the app and the API. |
| `BACKEND_REPLICAS` | Optional number of API instances. Default `2`. |
| `POSTGRES_MAX_POOL_SIZE` | Optional number of database connections of one API instance. Default `40`. All instances together must stay below `max_connections` of PostgreSQL (100). |
| `LOGIN_RATE_LIMIT`, `LOGIN_RATE_BURST` | Optional limit for login, registration, and forgotten passwords together, for each address. Defaults `10r/m` and `10`. |
| `API_RATE_LIMIT`, `API_RATE_BURST` | Optional limit for everything else of the API. Defaults `20r/s` and `60`. |
| `LEAVE_REQUEST_EXPIRE_DAYS` | Number of days before a pending leave request expires. |
| `COOKIE_SECURE` | Optional boolean for the `Secure` flag on the refresh-token cookie (defaults to `true` in Production, `false` in Development/Testing/Docker). |
| `NGINX_TRUSTED_PROXY`, `NGINX_REAL_IP_HEADER` | Optional reverse-proxy real-IP settings in `frontend/nginx.conf.template` (defaults `127.0.0.1` and `X-Forwarded-For`). |
| `APP_BASE_URL` | Address of the app for the links in emails, and for the way back from the company sign-in. Default in Docker Compose `http://localhost:<FRONTEND_PORT>`; `docker-compose.prod.yml` needs it. |
| `ATTACHMENTS_DIR` | Local folder of the attachments when S3 is not configured. Docker Compose sets it; outside of Docker the default is a temporary folder. |
| `ATTACHMENTS_S3_BUCKET`, `ATTACHMENTS_S3_ENDPOINT`, `ATTACHMENTS_S3_REGION`, `ATTACHMENTS_S3_ACCESS_KEY`, `ATTACHMENTS_S3_SECRET_KEY`, `ATTACHMENTS_S3_FORCE_PATH_STYLE`, `ATTACHMENTS_S3_PREFIX` | Optional S3 storage for the attachments, see [Attachments in S3](#attachments-in-s3). |
| `SMTP_HOST`, `SMTP_PORT`, `SMTP_FROM` | Mail server for the notifications, summaries, and reset links by email. In Docker Compose Mailpit, which only shows them. Production does not start Mailpit, and needs a real one. |
| `MAILPIT_PORT` | Optional host port of the Mailpit web page. Default `8025`. |
| `KAFKA_PORT` | Optional host port of Kafka. Default `9095`. |
| `OBSERVABILITY_ENABLED` | `true` sends traces and metrics. Default `false`. |
| `COMPOSE_PROFILES` | Optional. `monitoring` also starts Prometheus, Alertmanager, Grafana, Jaeger, Loki, Alloy, and the exporters, `backup` the automatic backups, and `s3` an S3 server. Separate several with a comma. |
| `ALERTMANAGER_CONFIG` | Optional path of your own Alertmanager configuration. Default `./docker/alertmanager/alertmanager.yml`. |
| `PROMETHEUS_PORT`, `ALERTMANAGER_PORT`, `GRAFANA_PORT`, `JAEGER_PORT`, `JAEGER_OTLP_PORT`, `LOKI_PORT` | Optional host ports of the monitoring. Defaults `9190`, `9093`, `3301`, `16687`, `4319`, `3100`. |

## API Endpoints

All responses use the shape `{ success, data, message, code }`. Lists of leave requests, notifications, and activity return one page as `data: { items, nextCursor }`: `limit` is 1 to 100 (default 20), and `cursor` takes the `nextCursor` of the page before. Notifications add `unreadCount`. Endpoints other than `/api/auth/*`, `/`, and health checks require a Bearer token.

| Method | Path | Who | Purpose |
| --- | --- | --- | --- |
| POST | `/api/auth/register` | Anyone with an invitation | Register with the role of the invitation and return tokens |
| POST | `/api/auth/invitation` | Anyone with an invitation | What the code in `registerKey` is for: role, name, and the departments to choose from, or `400 INVALID_INVITATION` |
| POST | `/api/auth/login` | Anyone | Log in and return tokens. `403 PASSWORD_CHANGE_REQUIRED` wants `newPassword` too, for the first HR admin in production, and `401 TWO_FACTOR_REQUIRED` a `code` |
| POST | `/api/auth/refresh` | Anyone with a refresh token | Rotate the refresh token (HttpOnly cookie or request body) and return a new token pair |
| POST | `/api/auth/logout` | Anyone with a refresh token | Revoke the refresh token and clear its cookie |
| POST | `/api/auth/logout-all` | Signed-in user | Revoke all active refresh tokens for the signed-in user |
| GET | `/api/auth/sessions` | Signed-in user | List the devices that are signed in, with `isCurrent` for this one |
| DELETE | `/api/auth/sessions/{id}` | Signed-in user | Sign out one device at once |
| POST | `/api/auth/change-password` | Signed-in user | Verify current password, update password, and revoke all sessions |
| POST | `/api/auth/forgot-password` | Anyone | Email a link for a new password. Always the same answer |
| POST | `/api/auth/reset-password` | Holder of the link | Set a new password with the `token` of the link, and revoke all sessions. `400 INVALID_RESET_TOKEN` when it is used or too old |
| POST | `/api/leave-requests` | Employee, Manager, HRAdmin | Submit a leave request (idempotent; checks overlap and balance). With `employeeId` an HR admin enters approved leave for that person. `draftId` deletes the own [draft](#drafts) with it |
| GET | `/api/leave-requests` | All roles | List requests scoped to the caller's role, with status, type, and date filters, and `cancellationRequested=true` for approved leave that waits to be cancelled. With `own=true` managers see their own, and with `withoutManager=true` HR admins see what they decide about |
| GET | `/api/leave-requests/{id}` | Owner, owner's manager, HRAdmin | Get one request |
| PUT | `/api/leave-requests/{id}` | Employee | Change an own pending request; needs the `version` that was read |
| PATCH | `/api/leave-requests/{id}/cancel` | Employee, Manager, HRAdmin | Cancel an own pending request and restore balance. HR admins cancel approved leave that HR entered |
| PATCH | `/api/leave-requests/{id}/request-cancellation` | Employee, Manager | Ask the manager, or HR without one, to cancel approved leave, with a `reason`. `409 LEAVE_STARTED` or `CANCELLATION_PENDING` when that is not possible |
| PATCH | `/api/leave-requests/{id}/cancellation/approve` | Manager, HRAdmin | Cancel the approved leave and restore balance; optional `?version=` |
| PATCH | `/api/leave-requests/{id}/cancellation/decline` | Manager, HRAdmin | Keep the leave approved; optional `?version=` |
| PATCH | `/api/leave-requests/{id}/approve` | Manager, HRAdmin | Approve a pending request from a managed employee, or for HR admins from somebody without a manager; optional `?version=`. `409 ATTACHMENT_REQUIRED` when the policy wants a file |
| POST | `/api/leave-requests/approve` | Manager, HRAdmin | Approve up to 100 requests, as `{ requests: [{ id, version }] }`. Answers `approved`, or `message` and `code`, for each. `400 INVALID_SELECTION` without one |
| PATCH | `/api/leave-requests/{id}/reject` | Manager, HRAdmin | Reject a pending request with a reason; optional `version` |
| POST | `/api/leave-requests/{id}/attachments` | Employee | Upload PDF/PNG/JPEG/WebP attachment (max 5 MB) |
| GET | `/api/leave-requests/{id}/attachments` | Owner, manager/delegate, HRAdmin | List attachments for a leave request |
| GET | `/api/leave-requests/{id}/attachments/{attachmentId}` | Owner, manager/delegate, HRAdmin | Download a leave attachment |
| DELETE | `/api/leave-requests/{id}/attachments/{attachmentId}` | Employee | Delete an attachment on a pending request |
| GET | `/api/leave-requests/{id}/comments` | Owner, manager/delegate, HRAdmin | Comments on a request, newest first (cursor-paginated) |
| POST | `/api/leave-requests/{id}/comments` | Owner, manager/delegate, HRAdmin | Write one, as `text` of up to 1,000 characters |
| GET | `/api/overtime-requests?toDecide=` | Signed-in user | Own requests for time off for overtime, or with `toDecide=true` those to decide about (cursor-paginated) |
| GET | `/api/overtime-requests/balance` | Employee, Manager | Days off that are left, and when they expire |
| POST | `/api/overtime-requests` | Employee, Manager | Ask for `days` (0.5 or 1) off for work on `workedOn`, with a `reason` |
| PATCH | `/api/overtime-requests/{id}/cancel` | Employee, Manager | Cancel an own request that waits |
| PATCH | `/api/overtime-requests/{id}/approve` | Manager, HRAdmin | Give the days |
| PATCH | `/api/overtime-requests/{id}/reject` | Manager, HRAdmin | Reject it with a `rejectionReason` |
| GET | `/api/my-data` | Signed-in user | A ZIP file with everything about the caller |
| GET | `/api/leave-drafts` | Signed-in user | List the own [drafts](#drafts), the one that changed last first |
| POST | `/api/leave-drafts` | Employee, Manager | Save a draft. Everything can be missing. `400 INVALID_DRAFT` or `409 TOO_MANY_DRAFTS` (10) |
| PUT | `/api/leave-drafts/{id}` | Employee, Manager | Replace everything in an own draft |
| DELETE | `/api/leave-drafts/{id}` | Signed-in user | Delete an own draft |
| GET | `/api/departments` | HRAdmin | List the departments, with the number of people |
| POST | `/api/departments` | HRAdmin | Add one, or `409 DUPLICATE_DEPARTMENT` |
| PUT | `/api/departments/{id}` | HRAdmin | Rename it for everybody in it |
| DELETE | `/api/departments/{id}` | HRAdmin | Delete an empty one, otherwise `409 DEPARTMENT_IN_USE` |
| GET | `/api/blocked-periods` | Signed-in user | Days without leave from today on. Others than HR admins only see what counts for them |
| POST | `/api/blocked-periods` | HRAdmin | Block days for a `department`, or `null` for everybody, with a `reason` |
| DELETE | `/api/blocked-periods/{id}` | HRAdmin | Allow leave on them again |
| GET | `/api/leave-availability?from=&to=` | Employee, Manager | Days left of this and booked later years, the own working days, the carried-over days and when they expire, and the days of a period on which the team is full |
| GET | `/api/leave-balance/history?employeeId=` | Signed-in user | When and why the own leave days changed, newest first (cursor-paginated). HR admins can ask for anybody |
| GET | `/api/team/leave-limit` | Manager | How many people of the team may be away on the same day |
| PUT | `/api/team/leave-limit` | Manager | Set that number, or `null` for no limit |
| GET | `/api/team/calendar?from=&to=` | Signed-in user | Team pending/approved leave entries and public holidays for a date window. Employees see `Away` instead of the leave type of colleagues |
| GET | `/api/team/calendar/feed-token` | Signed-in user | Get personal iCal (`.ics`) feed token |
| POST | `/api/team/calendar/feed-token/rotate` | Signed-in user | Rotate personal iCal feed token |
| GET | `/api/team/calendar.ics?token=&lang=` | Token holder | Subscribe to team leave & holiday iCalendar feed, in Thai with `lang=th` |
| GET | `/api/team/delegations` | Manager | List active and scheduled approval delegations |
| POST | `/api/team/delegations` | Manager | Delegate approval authority to another manager for a date range |
| DELETE | `/api/team/delegations/{id}` | Manager | Revoke a delegation |
| GET | `/api/leave-policy` | Signed-in user | Get organization leave policy (defaults, years of service, part-time staff, second approval, advance notice, sick attachment threshold, expiry of carried-over days, how long files, notifications, and the activity log are kept) |
| PUT | `/api/leave-policy` | HRAdmin | Update organization leave policy, or `400 INVALID_POLICY` |
| GET | `/api/leave-types` | Signed-in user | List the leave types with their rules, also hidden ones |
| POST | `/api/leave-types` | HRAdmin | Add a leave type and give every employee its days |
| PUT | `/api/leave-types/{name}` | HRAdmin | Change the rules of an added leave type, or hide it |
| GET | `/api/public-holidays?from=&to=` | Signed-in user | List public holidays excluded from working-day deductions and team limits |
| POST | `/api/public-holidays` | HRAdmin | Add a public holiday date, and give back the day to who has leave on it (`leaveAdjusted`) |
| POST | `/api/public-holidays/import` | HRAdmin | Add the missing holidays of a `.csv` (`2027-04-13,Songkran`) or `.ics` file, or `400 INVALID_HOLIDAY_FILE` with the wrong line |
| DELETE | `/api/public-holidays/{id}` | HRAdmin | Remove a public holiday |
| GET | `/api/notifications` | Signed-in user | List the caller's notifications |
| PATCH | `/api/notifications/{id}/read` | Signed-in user | Mark one notification read |
| PATCH | `/api/notifications/read-all` | Signed-in user | Mark all notifications read |
| GET | `/api/notifications/push` | Signed-in user | The public key to subscribe with, or `null` when it is off |
| POST | `/api/notifications/push/subscribe` | Signed-in user | Show notifications on a device, with the `endpoint`, `p256dh`, and `auth` of its browser. `400 INVALID_PUSH_SUBSCRIPTION` or `PUSH_OFF` |
| POST | `/api/notifications/push/unsubscribe` | Signed-in user | Stop it for the `endpoint` |
| GET | `/api/auth/company` | Anyone | Whether people can sign in with a company account, and its name |
| POST | `/api/auth/company/start` | Anyone | The address of the provider to go to. `503 COMPANY_SIGN_IN_UNAVAILABLE` when it does not answer |
| GET | `/api/auth/company/callback` | The provider | Comes back from there, sets the refresh cookie, and opens the app |
| GET | `/api/auth/company/link` | Signed-in user | The connected company account, or `null` |
| POST | `/api/auth/company/link` | Signed-in user | The address of the provider to connect an account. Needs `currentPassword` |
| DELETE | `/api/auth/company/link` | Signed-in user | Disconnect it |
| GET | `/api/auth/two-factor` | Signed-in user | Whether signing in needs a code, and how many recovery codes are left |
| POST | `/api/auth/two-factor/setup` | Signed-in user | Get a secret for an authenticator app. Needs `currentPassword` |
| POST | `/api/auth/two-factor/enable` | Signed-in user | Turn it on with a `code` of the app, and get 8 recovery codes once |
| POST | `/api/auth/two-factor/disable` | Signed-in user | Turn it off with `currentPassword` and a `code` |
| POST | `/api/admin/users/{id}/two-factor/reset` | HRAdmin | Turn it off for somebody else who lost the phone |
| GET | `/api/notifications/preferences` | Signed-in user | Get the preferences for emails |
| PUT | `/api/notifications/preferences` | Signed-in user | Enable/disable email notifications and set email address. Another address needs `currentPassword`, otherwise `400 CURRENT_PASSWORD_REQUIRED`, and gets a code by email. `summaryEmail` is `Off`, `Daily`, or `Weekly` |
| POST | `/api/notifications/preferences/email-code` | Signed-in user | Send another code to an address that is not confirmed, at most once a minute |
| POST | `/api/notifications/preferences/confirm-email` | Signed-in user | Confirm the address with the code from the email, otherwise `400 INVALID_EMAIL_CODE` |
| GET | `/api/admin/users` | HRAdmin | List users (cursor-paginated, optional `q` and `role` filters) with profiles, balances, and manager assignment |
| PATCH | `/api/admin/users/{id}/manager` | HRAdmin | Reassign or clear an employee's manager |
| PATCH | `/api/admin/users/{id}/balance` | HRAdmin | Adjust the annual and sick leave balances of an employee or manager, and with `otherLeaveBalances` those of added leave types (0.5-day increments) |
| PATCH | `/api/admin/users/{id}/profile` | HRAdmin | Change `firstName`, `lastName`, `department`, and `employedSince` (the first day of work) of an employee or manager |
| PATCH | `/api/admin/users/{id}/role` | HRAdmin | Make an employee a `Manager`, or a manager an `Employee` with an optional `managerUsername`; a manager with a team needs `replacementManagerUsername` |
| PATCH | `/api/admin/users/{id}/working-days` | HRAdmin | Set the `workingDays` of an employee or manager, such as `["Monday", "Tuesday"]` |
| PATCH | `/api/admin/users/{id}/last-working-day` | HRAdmin | Set or remove (`null`) the `lastWorkingDay`. Cancels and shortens later leave, and answers what changed and the annual days used too many |
| POST | `/api/admin/users/{id}/reset-password` | HRAdmin | Reset a user's password and revoke all active sessions |
| PATCH | `/api/admin/users/{id}/status` | HRAdmin | Activate or deactivate (soft-disable) a user account. Locks the user out at once and cancels pending requests; a manager with a team needs `replacementManagerUsername` |
| POST | `/api/admin/users/{id}/unlock` | HRAdmin | Manually clear failed login attempts and remove any active account lockout |
| GET | `/api/admin/rollovers` | HRAdmin | List completed yearly leave balance rollovers |
| POST | `/api/admin/rollover/preview` | HRAdmin | The days everybody would have after the rollover, and the conflicts. Changes nothing |
| POST | `/api/admin/rollover` | HRAdmin | Run idempotent yearly leave accrual rollover with carry-over cap. `409 LEAVE_ALREADY_BOOKED` names who booked more than the new year gives |
| GET | `/api/admin/reports/leave-requests.csv` | HRAdmin | Stream UTF-8 BOM CSV export of filtered leave requests (`lang=en\|th`) |
| GET | `/api/admin/reports/activity-logs.csv` | HRAdmin | Stream UTF-8 BOM CSV export of filtered activity logs (`lang=en\|th`) |
| GET | `/api/admin/analytics/summary?year=` | HRAdmin, Manager | Yearly leave analytics by month, department, type, and average approval hours; managers only see their own team |
| GET | `/api/admin/login-history` | HRAdmin | Cursor-paginated login audit history (success, invalid password, lockout) |
| GET | `/api/admin/invitations` | HRAdmin | List registration invitations (cursor-paginated) |
| POST | `/api/admin/invitations` | HRAdmin | Create a single-use, expiring registration invitation |
| POST | `/api/admin/invitations/import?checkOnly=&expiresInDays=` | HRAdmin | Check a `.csv` file of people, and create an invitation for each. Every row has its own `error`; with one, nothing is created. `400 INVALID_INVITATION_FILE` when the file cannot be read |
| DELETE | `/api/admin/invitations/{id}` | HRAdmin | Revoke an unused registration invitation |
| GET | `/api/admin/activity-logs` | HRAdmin | List leave request and admin activity, newest first |
| GET | `/api/webhooks` | HRAdmin | List the [webhooks](#webhooks), and how their messages went |
| POST | `/api/webhooks` | HRAdmin | Add one with `name` and `url`, and get its `secret` once. `400 INVALID_WEBHOOK` or `TOO_MANY_WEBHOOKS` (10) |
| POST | `/api/webhooks/{id}/test` | HRAdmin | Send a test message at once, or `409 WEBHOOK_FAILED` with the reason |
| POST | `/api/webhooks/{id}/retry` | HRAdmin | Send the messages again that were given up |
| DELETE | `/api/webhooks/{id}` | HRAdmin | Delete it, with the messages that wait |
| GET | `/api/admin/api-keys` | HRAdmin | List the [keys for other systems](#keys-for-other-systems), and when they were used last |
| POST | `/api/admin/api-keys` | HRAdmin | Add one with `name` and an optional `expiresOn`, and get the `key` once. There can be 20 |
| DELETE | `/api/admin/api-keys/{id}` | HRAdmin | Delete it, so it stops working at once |
| GET | `/api/integration/leave?from=&to=&changedSince=` | Another system with `X-Api-Key` | Approved and cancelled leave in the order in which it changed (cursor-paginated) |
| GET | `/api/failed-events` | HRAdmin | List the events that did not become a notification (cursor-paginated) |
| POST | `/api/failed-events/{id}/retry` | HRAdmin | Try one again at once, or `409 EVENT_FAILED_AGAIN` |
| DELETE | `/api/failed-events/{id}` | HRAdmin | Remove one without a notification |
| GET | `/api/activity-archives` | HRAdmin | List the months of the activity log that are in files |
| GET | `/api/activity-archives/{id}` | HRAdmin | Download one month as CSV |

## API Documentation

OpenAPI is generated with built-in `Microsoft.AspNetCore.OpenApi`, not Swashbuckle.

After the backend starts, the OpenAPI document is available at:

```text
http://localhost:4200/openapi/v1.json
```

## Technical Concepts and Learning Guides

[Follow a real user journey in the Guided Walkthrough](docs/concepts.md) · [Leave Event Contract](docs/events/leave-events.md) · [Observability & Alerts Runbook](docs/observability/operations-and-alerts.md)

| Area | Documentation |
| --- | --- |
| Architecture & Boundaries | [Modular Monolith](docs/concepts/modular-monolith.md) · [Module Contracts and Boundaries](docs/concepts/module-contracts-and-boundaries.md) · [API Envelope and Error Handling](docs/concepts/api-envelope-and-error-handling.md) |
| Authentication & Security | [Password Hashing and Registration](docs/concepts/password-hashing-and-registration.md) · [JWT and Role Authorization](docs/concepts/jwt-and-role-authorization.md) · [Refresh Token Rotation](docs/concepts/refresh-token-rotation.md) |
| Leave Domain & Concurrency | [Leave Request Lifecycle](docs/concepts/leave-request-lifecycle.md) · [Team Leave Limit](docs/concepts/team-leave-limit.md) · [Pessimistic Locking and Deadlocks](docs/concepts/pessimistic-locking-and-deadlocks.md) · [Optimistic Concurrency with xmin](docs/concepts/optimistic-concurrency-xmin.md) · [Idempotency and Overlap Protection](docs/concepts/idempotency-and-overlap-protection.md) · [Background Expiry Job](docs/concepts/background-expiry-job.md) |
| Database & Performance | [Schema Ownership and Migrations](docs/concepts/schema-ownership-and-migrations.md) · [Cursor Pagination](docs/concepts/cursor-pagination.md) · [Indexes and Query Plans](docs/concepts/indexes-and-query-plans.md) |
| Events & Realtime | [Transactional Outbox](docs/concepts/transactional-outbox.md) · [Kafka Consumer and Dead Letters](docs/concepts/kafka-consumer-and-dead-letters.md) · [Idempotent Notifications](docs/concepts/idempotent-notifications.md) · [SignalR and Redis Backplane](docs/concepts/signalr-and-redis-backplane.md) |
| Frontend (Angular 22) | [Angular Signals Stores](docs/concepts/angular-signals-stores.md) · [Auth Interceptor and Refresh Sharing](docs/concepts/auth-interceptor-and-refresh-sharing.md) · [Role Visibility and Routing](docs/concepts/role-visibility-and-routing.md) · [Optimistic UI and Date Filtering](docs/concepts/optimistic-ui-and-date-filtering.md) |
| Infrastructure & Proxy | [Nginx Proxy and Rate Limiting](docs/concepts/nginx-proxy-and-rate-limiting.md) · [Docker Compose and Multi-Stage Builds](docs/concepts/docker-compose-and-multi-stage-builds.md) · [Health Checks and Failover](docs/concepts/health-checks-and-failover.md) |
| Observability & Testing | [OpenTelemetry, Prometheus, and Jaeger](docs/concepts/opentelemetry-prometheus-jaeger.md) · [Testcontainers and Architecture Tests](docs/concepts/testcontainers-and-architecture-tests.md) |

## Known Limitations

- **The company sign-in was only tested with a stand-in provider**: Try it with your own registration at Microsoft or Google before people depend on it.
- **Local HTTP default**: Local Docker Compose uses `frontend/nginx.conf.template` (HTTP port 80) with `COOKIE_SECURE=false` for localhost convenience. For production, use `docker-compose.prod.yml` (`docker compose -f docker-compose.yml -f docker-compose.prod.yml up -d`) with TLS certificates, `COOKIE_SECURE=true`, and `NGINX_TRUSTED_PROXY`.
- **Password reset links only go to confirmed addresses**: Users confirm the address in their account settings with a code from an email. Addresses from before this was added count as not confirmed, so their users have to do it once.
- **Two versions at the same time**: During an update, the old instances do not know new types of events and move them to the dead letters. HR can try these again afterwards, in the admin area.
- **Alerts need a receiver**: Alertmanager sends them to Mailpit by default, which production does not start. Copy `docker/alertmanager/alertmanager.prod.example.yml` outside Git, configure SMTP/Slack receivers, and set `ALERTMANAGER_CONFIG`.
- **Push messages were tested with a stand-in service**: Try them once on your own phones, and your own mail server too, before people depend on them.
- **New texts need Thai**: The Thai texts of API messages are in `frontend/src/app/core/i18n.th.ts`, and `ThaiTextTests` fails when one is missing.
