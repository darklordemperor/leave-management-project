# Modular Monolith

[README](../../README.md#architecture) · [Guide](../concepts.md#architecture-overview) · Architecture

## Why split one ASP.NET Core API into five modules without running separate services?

When an organization grows, teams want clear ownership over users, leave requests, notifications, and admin reports. Splitting those into four separate microservices introduces network latency, distributed transactions, and extra deployment pipelines. Keeping everything in one unstructured folder, however, quickly turns into tangled dependencies where a notification change accidentally queries user passwords.

A **modular monolith** keeps one deployable process (`LeaveManagement.API`) and one PostgreSQL database while dividing the code into isolated .NET projects under `backend/Modules/`. Each module owns its own PostgreSQL schema, endpoints, services, repositories, and domain entities, and communicates with other modules only through explicit public `Contracts/` or Kafka events.

```mermaid
flowchart TD
    Host["LeaveManagement.API Host\n(Program.cs + Modules.cs)"]
    Admin["Admin\n(no schema)"]
    Notif["Notifications\n(schema: notifications)"]
    Leave["Leave\n(schema: leave)"]
    Identity["Identity\n(schema: identity)"]
    Shared["Shared\n(schema: messaging)"]

    Host --> Admin
    Host --> Notif
    Host --> Leave
    Host --> Identity
    Host --> Shared

    Admin --> Identity
    Admin --> Leave
    Leave --> Identity
    Notif -. "LeaveEvent (Kafka)" .-> Leave
```

*Note: Every business module also depends on `Shared` for technical primitives (`ApiResults`, `AppDbContext`, `ITransactionRunner`, `IOutbox`), omitted from the arrows above for clarity.*

## How the project implements it

[Modules.cs · L9–29](../../backend/LeaveManagement.API/Modules.cs#L9-L29)

```csharp
/// <summary>The only place that knows all modules.</summary>
public static class Modules
{
    public static IServiceCollection AddModules(this IServiceCollection services, IConfiguration configuration)
    {
        return services
            .AddSharedModule()
            .AddIdentityModule(configuration)
            .AddLeaveModule()
            .AddNotificationsModule(configuration)
            .AddAdminModule();
    }

    public static void MapModules(this IEndpointRouteBuilder app)
    {
        app.MapIdentityModule();
        app.MapLeaveModule();
        app.MapNotificationsModule();
        app.MapAdminModule();
    }
}
```

`LeaveManagement.API` acts strictly as the **composition root**. `Modules.cs` is the single file that references all five module assemblies to register DI services (`Add...Module`) and map Minimal API routes (`Map...Module`). No business logic lives in the host project.

[LeaveManagementDbContext.cs · L6–9](../../backend/LeaveManagement.API/Data/LeaveManagementDbContext.cs#L6-L9)

```csharp
/// <summary>Puts the tables of all modules together, so that there is one history of migrations.</summary>
public sealed class LeaveManagementDbContext(
    DbContextOptions<LeaveManagementDbContext> options,
    IEnumerable<IModuleModel> modules) : AppDbContext(options, modules);
```

Because every module registers an `IModuleModel` implementation (`IdentityModel`, `LeaveModel`, `NotificationsModel`, `MessagingModel`) with `AppDbContext`, a single PostgreSQL transaction can span modules when genuinely required—such as creating an `identity."Users"` row and a `leave."EmployeeProfiles"` row atomically during registration—while still keeping each module's tables in its own schema.

## What happens when it fails?

- **Accidental coupling**: If a developer tries to use a repository or entity from another module directly, the C# compiler rejects it because everything outside `Contracts/` is `internal`.
- **Scaling bottleneck trade-off**: Because all modules deploy in the same container, you cannot scale `Notifications` independently of `Leave`. Instead, Docker Compose scales the entire API horizontally (`BACKEND_REPLICAS`, default `2`), coordinating shared work with PostgreSQL advisory locks, Kafka consumer groups, and Redis.

## What to check

Run the architecture test suite to verify module assembly references and schema isolation:

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~ModuleBoundaryTests"
```

Expected result: All `ModuleBoundaryTests` pass, confirming that no module references a disallowed module or leaks non-contract types.

Related · [Module Contracts and Boundaries](module-contracts-and-boundaries.md) · [Schema Ownership and Migrations](schema-ownership-and-migrations.md)

---

Previous · [Guided Walkthrough](../concepts.md) · Next · [Module Contracts and Boundaries](module-contracts-and-boundaries.md)
