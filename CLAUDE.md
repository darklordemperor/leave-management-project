# Claude Code Instructions

## Architecture Rules

- Keep endpoint mappings thin. They should validate route-level concerns and delegate business behavior to services.
- Service layer orchestrates application behavior. Services call repositories, fire SignalR notifications, and create notification records.
- Use repository interfaces for database access. EF Core `DbContext` usage belongs in repositories, EF configuration, migrations, and startup migration code.
- Wrap API responses in `{ success: bool, data: T?, message: string?, code: string? }`.
- Use global exception handling middleware for unhandled exceptions and return the same response shape.

## C# 14 Conventions

- Use primary constructors for services, repositories, endpoint-support classes, and middleware where appropriate.
- Prefer collection expressions for list and array initialization.
- Use the `field` keyword for property backing fields where it makes property validation clearer.

## EF Core 10 Rules

- Use native JSON column types for metadata added later.
- Background services must resolve scoped dependencies through `IServiceScopeFactory`.
- Never inject `DbContext` directly into singleton services.
- Run migrations automatically on startup only in development.

## General Rules

- Store all `DateTime` values as UTC.
- Use `DateOnly` for leave start and end dates.
- Angular code uses standalone components only. Do not introduce NgModules.
- Angular services and components should use the `inject()` function pattern.
