# Employee Leave Management System

Full-stack leave management monorepo.

## Stack

- Backend: ASP.NET Core 10 Web API, C# 14, EF Core 10, built-in OpenAPI
- Frontend: Angular 22, Angular Material, `@microsoft/signalr`
- Database: PostgreSQL 16 via Docker
- Auth target: JWT access and refresh tokens
- Realtime target: SignalR notifications
- Background jobs target: `IHostedService` for stale leave request expiration
- Containers: Docker Compose

## Run

```powershell
docker compose up --build
```

Services:

- Backend: `http://localhost:8080`
- Frontend: `http://localhost:4200`
- Health: `http://localhost:8080/health`
- OpenAPI: `http://localhost:8080/openapi/v1.json`
