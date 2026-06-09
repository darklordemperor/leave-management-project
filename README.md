# Employee Leave Management System

Full-stack Employee Leave Management System for submitting, reviewing, and tracking employee leave requests.

## Project Overview

The system supports three roles:

- **HRAdmin** can view all leave requests and use the admin area for user oversight.
- **Manager** can view requests from assigned team employees, approve pending requests, or reject them with a reason.
- **Employee** can register, submit leave requests, cancel pending requests, and receive realtime notifications when a request is rejected or expired.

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
| Health checks | ASP.NET Core Health Checks, AspNetCore.HealthChecks.NpgSql, UI Client | 10.x compatible |
| Frontend | Angular | 22 |
| UI | Angular Material | 22 |
| Frontend state | Angular Signals | 22 |
| SignalR client | @microsoft/signalr | Latest compatible with Angular 22 |
| Node | Node.js | 25.81.0 project target, Node 22 local prerequisite |
| Database | PostgreSQL | 16-alpine |
| Backend build image | mcr.microsoft.com/dotnet/sdk | 10.0 |
| Backend runtime image | mcr.microsoft.com/dotnet/aspnet | 10.0 |
| Containers | Docker Compose | Latest Docker Desktop compatible |

## Architecture

```text
Angular 22 frontend
  |
  | HTTP Bearer JWT
  v
ASP.NET Core 10 Web API
  |
  | EF Core 10 / Npgsql
  v
PostgreSQL 16
```

The frontend keeps the access token in memory through Angular Signals. API calls use an HTTP interceptor that attaches the Bearer token and retries once through the refresh-token endpoint when a request returns `401`.

SignalR runs at `/hubs/notifications`. After login, the frontend connects to the hub and joins the authenticated user's group. When a manager rejects a request or the background service expires a stale request, the backend stores a notification and broadcasts it to the employee.

`LeaveRequestExpiryService` runs as an ASP.NET Core hosted background service. It periodically finds expired pending requests, marks them expired, restores balances, creates notifications, and broadcasts realtime updates.

## Getting Started

### Prerequisites

- Docker Desktop
- Node 22
- .NET SDK 10

### Run With Docker

```bash
cp .env.example .env
docker compose up --build
```

### URLs

| Service | URL |
| --- | --- |
| Frontend | http://localhost:4200 |
| API | http://localhost:8080 |
| OpenAPI JSON | http://localhost:8080/openapi/v1.json |
| Health | http://localhost:8080/health |

## Default Credentials

| Role | Username | Password |
| --- | --- | --- |
| HRAdmin | `hradmin` | `Admin@123` |

## Registration Flow

Users register through `/api/auth/register` or the Angular registration page.

The `registerKey` field accepts any non-empty string. It is intentionally simple for this bootstrap project and should be replaced with a production-grade invitation or approval flow before real deployment.

## Leave Request State Machine

```text
[Pending] --approve--> [Approved]
[Pending] --reject---> [Rejected]
[Pending] --cancel---> [Cancelled]
[Pending] --expired--> [Expired]  <- background job (30 days)
```

Only pending requests can move to another status. Approved, rejected, cancelled, and expired requests are terminal.

## Background Services

`LeaveRequestExpiryService` runs every 1 hour using `PeriodicTimer`.

For every leave request where `Status = Pending` and `ExpiresAt <= DateTime.UtcNow`, it:

- Sets the request status to `Expired`.
- Updates `UpdatedAt`.
- Restores employee leave balance for annual or sick leave.
- Creates a `RequestExpired` notification.
- Broadcasts the notification to the employee's SignalR group.

The expiration window is controlled by `LEAVE_REQUEST_EXPIRE_DAYS`, which defaults to `30`.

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
| `JWT_SECRET` | Secret used to sign JWT access tokens. Must be at least 32 characters. |
| `JWT_ISSUER` | JWT issuer claim value. |
| `JWT_AUDIENCE` | JWT audience claim value. |
| `JWT_EXPIRY_MINUTES` | Access token lifetime in minutes. |
| `REFRESH_TOKEN_EXPIRY_DAYS` | Refresh token lifetime in days. |
| `BACKEND_PORT` | Host port mapped to backend container port `8080`. |
| `FRONTEND_PORT` | Host port mapped to frontend container port `4200`. |
| `LEAVE_REQUEST_EXPIRE_DAYS` | Number of days before a pending leave request expires. |

## API Documentation

OpenAPI is generated with built-in `Microsoft.AspNetCore.OpenApi`, not Swashbuckle.

After the backend starts, the OpenAPI document is available at:

```text
http://localhost:8080/openapi/v1.json
```
