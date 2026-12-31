# Schema Ownership and Migrations

[README](../../README.md#architecture) · [Guide](../concepts.md#architecture-overview) · Database & Performance

## How do four PostgreSQL schemas share one EF Core migration history and migrate safely across replicas?

When Docker Compose boots two API replicas against a fresh PostgreSQL database at the exact same instant, both containers call `MigrateAsync()`. Even though EF Core creates a migration lock table inside the target database, two replicas racing to create the database itself can collide. At the same time, each module needs strict table ownership in its own PostgreSQL schema (`identity`, `leave`, `notifications`, `messaging`).

The host combines all `IModuleModel` configurations into `LeaveManagementDbContext` (keeping one linear migration history in `public."__EFMigrationsHistory"`), forces `SearchPath = "public"`, and serializes startup migrations across replicas using a PostgreSQL session advisory lock (`pg_advisory_lock(7201002)`) acquired against the always-existing `postgres` system database.

```mermaid
flowchart TD
    R1["API Replica #1 Startup"] --> Lock["pg_advisory_lock(7201002)\non database 'postgres'"]
    R2["API Replica #2 Startup"] --> Lock
    Lock -->|Replica #1 wins| Mig["EF Core MigrateAsync()\nApplies 9 migrations across\nidentity, leave, notifications, messaging"]
    Mig --> Rel["Close connection -> releases lock"]
    Rel --> R2Go["Replica #2 acquires lock,\nsees 0 pending migrations, starts"]
```

## How the project implements it

[DatabaseExtensions.cs · L8–46](../../backend/LeaveManagement.API/Data/DatabaseExtensions.cs#L8-L46)

```csharp
    private const long MigrationLock = 7_201_002;

    public static DbContextOptionsBuilder UseLeaveDatabase(this DbContextOptionsBuilder options, string connectionString)
    {
        var settings = new NpgsqlConnectionStringBuilder(connectionString)
        {
            // Otherwise PostgreSQL first looks in the schema with the name of the user. A user "leave" would not find the
            // history of the migrations there and create everything again
            SearchPath = "public"
        };
        // Deadlocks count as transient failures, so the transaction that PostgreSQL ended runs again
        return options.UseNpgsql(
            settings.ConnectionString, npgsql => npgsql.EnableRetryOnFailure(3, TimeSpan.FromSeconds(1), null));
    }

    /// <summary>
    /// For instances that start together: one creates the tables, the others wait for it. The lock of EF Core alone
    /// does not hold them back from a new database.
    /// </summary>
    public static async Task MigrateOneAtATimeAsync(
        this LeaveManagementDbContext db,
        CancellationToken cancellationToken = default)
    {
        // In the database that always exists, because ours may not yet. Closing the connection releases the lock
        var connectionString = new NpgsqlConnectionStringBuilder(db.Database.GetConnectionString())
        {
            Database = "postgres",
            Pooling = false
        };
        await using var connection = new NpgsqlConnection(connectionString.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand($"SELECT pg_advisory_lock({MigrationLock})", connection)
        {
            CommandTimeout = 0
        };
        await command.ExecuteNonQueryAsync(cancellationToken);

        await db.Database.MigrateAsync(cancellationToken);
    }
```

Setting `Pooling = false` on the lock connection guarantees that disposing the connection immediately closes the physical PostgreSQL session and releases the advisory lock, rather than returning a locked session to the pool.

[Program.cs · L44–49](../../backend/LeaveManagement.API/Program.cs#L44-L49)

```csharp
if (app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Docker"))
{
    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<LeaveManagementDbContext>();
    await db.MigrateOneAtATimeAsync();
}
```

Automatic migrations run **only** in `Development` and `Docker`. In production, migrations must be applied intentionally out-of-band (for example, via `dotnet ef database update` or generated SQL scripts).

## What happens when it fails?

- **Model drift**: If a developer changes an entity without creating a migration, `ModuleBoundaryTests.The_migrations_are_up_to_date_with_the_modules` fails immediately (`db.Database.HasPendingModelChanges()`).
- **Connection pool ceiling**: Each replica sets `Maximum Pool Size` to `POSTGRES_MAX_POOL_SIZE` (default `40`). With 2 replicas, total max connections = `80`, safely below PostgreSQL's default `max_connections = 100`. Increasing `BACKEND_REPLICAS` requires lowering `POSTGRES_MAX_POOL_SIZE` or raising PostgreSQL's `max_connections`.

## What to check

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~MigrationTests|FullyQualifiedName~The_migrations_are_up_to_date"
```

Expected result: Verifies all 9 migrations apply cleanly on a fresh PostgreSQL database and match the current EF Core model snapshot.

Related · [Modular Monolith](modular-monolith.md) · [Indexes and Query Plans](indexes-and-query-plans.md)

---

Previous · [Background Expiry Job](background-expiry-job.md) · Next · [Cursor Pagination](cursor-pagination.md)
