# LeaveManagement.API

ASP.NET Core 10 Web API for the Employee Leave Management System.

## Key Endpoints

- `GET /health`
- `GET /health/live`
- `GET /health/ready`
- `GET /openapi/v1.json`

## Database

EF Core 10 uses PostgreSQL via `Npgsql.EntityFrameworkCore.PostgreSQL`.

Connection settings are read from environment variables:

- `POSTGRES_DB`
- `POSTGRES_USER`
- `POSTGRES_PASSWORD`
- `POSTGRES_PORT`
