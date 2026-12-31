# Testcontainers and Architecture Tests

[README](../../README.md#run-tests) · [Guide](../concepts.md#step-7-failure-handling-observability-and-verification) · Observability & Testing

## How do xUnit, Testcontainers (PostgreSQL + Kafka), Vitest, and `ModuleBoundaryTests` verify real concurrency and boundaries?

In-memory EF Core providers and SQLite do not support PostgreSQL's `SELECT ... FOR UPDATE`, `xmin` row versions, partial unique indexes, `CHECK` constraints, or advisory locks. Testing concurrency against an in-memory fake would pass even if every row lock were broken.

Instead, `LeaveManagement.API.Tests` uses **Testcontainers** to spin up a real **PostgreSQL 16** container (and a real **Apache Kafka 3.9** container for `EventDeliveryTests`). To keep the suite fast while running test classes in parallel, `PostgresServer` migrates a single `leave_template` database once per test run and clones it via `CREATE DATABASE ... TEMPLATE leave_template` for every test class. On the frontend, **Vitest + jsdom** tests Angular signal stores, pipes, date helpers, and components.

```mermaid
flowchart TD
    Run["dotnet test LeaveManagement.slnx"] --> PG["PostgresServer (Singleton)\nStarts 1x postgres:16-alpine\nMigrates leave_template once"]
    PG --> Clone1["Class A: CREATE DATABASE test_... TEMPLATE leave_template"]
    PG --> Clone2["Class B: CREATE DATABASE test_... TEMPLATE leave_template"]
    Clone1 --> API1["LeaveApiFactory\n(Testing env, hosted services removed)"]
    Clone2 --> API2["EventDeliveryTests\n(+ Testcontainers Kafka 3.9 + Outbox/Consumer)"]
    FE["cd frontend && npm test"] --> Vitest["Vitest 4 + jsdom\n7 spec files"]
```

## How the project implements it

[PostgresServer.cs · L18–39](../../backend/LeaveManagement.API.Tests/Infrastructure/PostgresServer.cs#L18-L39)

```csharp
    private const string TemplateDatabase = "leave_template";

    private static readonly Lazy<Task<PostgreSqlContainer>> Container = new(StartAsync);
    private static readonly SemaphoreSlim Creating = new(1, 1);

    public static async Task<string> CreateDatabaseAsync(bool migrated = true)
    {
        var container = await Container.Value;
        var name = $"test_{Guid.NewGuid():N}";

        await Creating.WaitAsync();
        try
        {
            await ExecuteAsync(container.GetConnectionString(), $"CREATE DATABASE {name} TEMPLATE {(migrated ? TemplateDatabase : "template0")}");
        }
        finally
        {
            Creating.Release();
        }

        return ConnectionString(container, name);
    }
```

PostgreSQL is launched with `max_connections=300`, `fsync=off`, and `synchronous_commit=off` because test data does not need crash durability. `Creating` (`SemaphoreSlim(1, 1)`) serializes `CREATE DATABASE ... TEMPLATE` calls (since PostgreSQL forbids concurrent clones from the same template), while every test class runs its actual assertions in parallel against its own isolated database.

[LeaveApiFactory.cs · L17–35](../../backend/LeaveManagement.API.Tests/Infrastructure/LeaveApiFactory.cs#L17-L35)

```csharp
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var database = new NpgsqlConnectionStringBuilder(ConnectionString);

        builder.UseEnvironment("Testing");
        builder.UseSetting("POSTGRES_HOST", database.Host);
        builder.UseSetting("POSTGRES_PORT", database.Port.ToString());
        builder.UseSetting("POSTGRES_DB", database.Database);
        builder.UseSetting("POSTGRES_USER", database.Username);
        builder.UseSetting("POSTGRES_PASSWORD", database.Password);
        builder.UseSetting("JWT_SECRET", "test-secret-key-minimum-32-characters-long");
        builder.UseSetting("JWT_ISSUER", "LeaveManagementAPI");
        builder.UseSetting("JWT_AUDIENCE", "LeaveManagementClient");
        builder.UseSetting("JWT_EXPIRY_MINUTES", "60");
        builder.UseSetting("REFRESH_TOKEN_EXPIRY_DAYS", "7");
        builder.UseSetting("KAFKA_BOOTSTRAP_SERVERS", KafkaBootstrapServers);

        builder.ConfigureServices(services => services.RemoveAll<IHostedService>());
    }
```

Removing `IHostedService` registrations in `LeaveApiFactory` keeps endpoint tests deterministic (events stay inspectable in `messaging."OutboxEvents"`), while `EventDeliveryTests` and `LeaveRequestExpiryServiceTests` explicitly start `OutboxPublisher`, `LeaveEventConsumer`, or invoke `LeaveRequestExpiryService.ProcessExpiredRequestsAsync`.

## What happens when it fails?

- **Docker not running**: Backend Testcontainers tests fail to start because they require a reachable Docker daemon. Frontend Vitest tests (`cd frontend && npm test`) have no Docker dependency and run offline.
- **Known testing gaps**: End-to-end browser tests (e.g., Playwright) and CI/CD workflows (`.github/workflows/`) are not currently configured in this repository.

## What to check

Run both test suites and the frontend production build:

```bash
dotnet test LeaveManagement.slnx
cd frontend && npm test && npm run build
```

Expected result: All backend xUnit tests (API, concurrency, team limit, messaging, migrations, OpenAPI, and module boundary tests) and all frontend Vitest specs pass, and Angular builds cleanly to `frontend/dist/`.

Related · [Module Contracts and Boundaries](module-contracts-and-boundaries.md) · [Pessimistic Locking and Deadlocks](pessimistic-locking-and-deadlocks.md)

---

Previous · [OpenTelemetry, Prometheus, and Jaeger](opentelemetry-prometheus-jaeger.md) · Next · [Back to Guided Walkthrough](../concepts.md)
