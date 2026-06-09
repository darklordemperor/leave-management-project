# LeaveManagement.API

ASP.NET Core 10 Web API for the Employee Leave Management System.

## Project

The API provides:

- JWT authentication with refresh-token rotation.
- Employee, manager, and HR admin leave request workflows.
- SignalR notifications at `/hubs/notifications`.
- PostgreSQL persistence through EF Core 10 and Npgsql.
- Health checks at `/health`, `/health/live`, and `/health/ready`.
- Built-in OpenAPI documentation at `/openapi/v1.json`.

## EF Core Migrations

Run commands from the `backend` directory:

```bash
dotnet ef migrations add InitialCreate --project LeaveManagement.API
dotnet ef database update --project LeaveManagement.API
```

The project already includes the initial code-first migration. Use a new migration name when changing the schema after the bootstrap state.

## Configuration

Connection and runtime settings are read from environment variables loaded by Docker Compose:

- `POSTGRES_DB`
- `POSTGRES_USER`
- `POSTGRES_PASSWORD`
- `POSTGRES_PORT`
- `JWT_SECRET`
- `JWT_ISSUER`
- `JWT_AUDIENCE`
- `JWT_EXPIRY_MINUTES`
- `REFRESH_TOKEN_EXPIRY_DAYS`
- `LEAVE_REQUEST_EXPIRE_DAYS`

## Default Admin

The database seed creates one HR admin user:

- Username: `hradmin`
- Password: `Admin@123`
