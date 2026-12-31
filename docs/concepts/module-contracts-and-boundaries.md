# Module Contracts and Boundaries

[README](../../README.md#architecture) · [Guide](../concepts.md#architecture-overview) · Architecture

## What stops one module from reaching into another module's tables or internals?

In a typical monolith, any service can inject any repository or join any table. Over time, a shortcut like joining `identity."Users"` inside `LeaveRequestRepository` makes it impossible to change user storage without breaking leave queries.

This project enforces **compile-time and test-time module boundaries**. Every class outside a module's `Contracts/` folder (and its `*Module` registration class) is declared `internal`. Cross-module communication must either go through a synchronous contract interface (`IUserDirectory`, `IStaffDirectory`, `INewUserHandler`) or an asynchronous Kafka event (`LeaveEvent`).

```mermaid
flowchart LR
    subgraph Allowed["Allowed Directions (Acyclic)"]
        Admin --> Identity
        Admin --> Leave
        Leave --> Identity
        Notifications -->|Contracts only| Leave
    end
    Tests["ModuleBoundaryTests.cs"] -. "Verifies assemblies,\nexported types, schemas,\nforeign keys" .-> Allowed
```

## How the project implements it

[ModuleBoundaryTests.cs · L21–29](../../backend/LeaveManagement.API.Tests/Architecture/ModuleBoundaryTests.cs#L21-L29)

```csharp
    /// <summary>Every module and the modules it may use. Add a line here only on purpose, and never a circle.</summary>
    private static readonly Dictionary<Type, Type[]> Allowed = new()
    {
        [typeof(SharedModule)] = [],
        [typeof(IdentityModule)] = [typeof(SharedModule)],
        [typeof(LeaveModule)] = [typeof(SharedModule), typeof(IdentityModule)],
        [typeof(NotificationsModule)] = [typeof(SharedModule), typeof(LeaveModule)],
        [typeof(AdminModule)] = [typeof(SharedModule), typeof(IdentityModule), typeof(LeaveModule)]
    };
```

`ModuleBoundaryTests` encodes the exact allowed dependency DAG. If someone adds a project reference from `Identity` to `Leave` or from `Notifications` to `Identity`, the `A_module_uses_only_the_modules_it_may` theory fails immediately.

[ModuleBoundaryTests.cs · L54–78](../../backend/LeaveManagement.API.Tests/Architecture/ModuleBoundaryTests.cs#L54-L78)

```csharp
    [Theory]
    [MemberData(nameof(Modules))]
    public void A_module_shows_others_only_its_contracts(Type module)
    {
        if (module == typeof(SharedModule))
        {
            return; // Everything public there is for the modules
        }

        var name = module.Assembly.GetName().Name;
        var leaks = module.Assembly.GetExportedTypes()
            .Where(type => type != module && type.Namespace != $"{name}.Contracts")
            .Select(type => type.FullName);

        Assert.Empty(leaks);
    }

    [Fact]
    public void Every_table_is_in_the_schema_of_its_module()
    {
        using var db = NewContext();

        Assert.All(db.Model.GetEntityTypes(), entity =>
            Assert.Equal(Schemas[entity.ClrType.Assembly], entity.GetSchema()));
    }

    [Fact]
    public void No_foreign_key_leaves_its_module()
    {
        using var db = NewContext();

        Assert.All(db.Model.GetEntityTypes().SelectMany(entity => entity.GetForeignKeys()), key =>
            Assert.Equal(key.DeclaringEntityType.GetSchema(), key.PrincipalEntityType.GetSchema()));
    }
```

These tests inspect the compiled assemblies and the EF Core `IModel`:
1. No public type may exist outside `<Module>.Contracts` (except the `*Module` class itself).
2. Every EF Core entity must map to its owning module's PostgreSQL schema (`identity`, `leave`, `notifications`, `messaging`).
3. No foreign key may reference a table in a different schema.

## What happens when it fails?

- **Making an internal class public** triggers `A_module_shows_others_only_its_contracts` failure during `dotnet test`.
- **Adding a cross-schema foreign key** fails `No_foreign_key_leaves_its_module`.
- **Raw SQL**: `Raw_SQL_names_only_tables_of_its_module` also reads the SQL strings in the source code of each module, and fails when one names the schema of another module. It only finds names that are written in the SQL, not ones that are put together while the program runs.

## What to check

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~ModuleBoundaryTests"
```

Expected result: All 13 test cases (theories + facts) pass without needing a running PostgreSQL instance for the metadata checks.

Related · [Modular Monolith](modular-monolith.md) · [Testcontainers and Architecture Tests](testcontainers-and-architecture-tests.md)

---

Previous · [Modular Monolith](modular-monolith.md) · Next · [API Envelope and Error Handling](api-envelope-and-error-handling.md)
