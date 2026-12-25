using LeaveManagement.API.Data;
using LeaveManagement.Identity;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;

namespace LeaveManagement.API.Tests.Infrastructure;

/// <summary>
/// One PostgreSQL container for the whole test run. Every test class gets its own database, copied from a template
/// that the real migrations created, so classes can run in parallel.
/// </summary>
public static class PostgresServer
{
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

    /// <summary>Empties every table, but keeps the HR admin that the migrations created.</summary>
    public static Task ResetAsync(string connectionString)
    {
        return ExecuteAsync(connectionString, $"""
            DO $$
            BEGIN
                EXECUTE (
                    SELECT 'TRUNCATE ' || string_agg(format('%I.%I', schemaname, tablename), ', ')
                    FROM pg_tables
                    WHERE schemaname IN ('identity', 'leave', 'notifications', 'messaging') AND tablename <> 'Users');
                DELETE FROM identity."Users" WHERE "Id" <> '{IdentityModel.SeedHrAdminId}';
            END $$;
            """);
    }

    /// <summary>The tables of all modules, without the rest of the API.</summary>
    public static LeaveManagementDbContext NewContext(string connectionString)
    {
        using var modules = new ServiceCollection()
            .AddModules(new ConfigurationBuilder().Build())
            .BuildServiceProvider();
        return new LeaveManagementDbContext(
            (DbContextOptions<LeaveManagementDbContext>)new DbContextOptionsBuilder<LeaveManagementDbContext>()
                .UseLeaveDatabase(connectionString).Options,
            modules.GetServices<IModuleModel>());
    }

    private static async Task<PostgreSqlContainer> StartAsync()
    {
        // Nothing here has to survive a crash, so the server does not wait for the disk
        var container = new PostgreSqlBuilder("postgres:16-alpine")
            .WithCommand("-c", "max_connections=300", "-c", "fsync=off", "-c", "synchronous_commit=off")
            .Build();
        await container.StartAsync();

        // A template must not have open connections, so this one is not pooled
        await using var db = NewContext(ConnectionString(container, TemplateDatabase, pooling: false));
        await db.Database.MigrateAsync();
        return container;
    }

    private static string ConnectionString(PostgreSqlContainer container, string database, bool pooling = true)
    {
        return new NpgsqlConnectionStringBuilder(container.GetConnectionString())
        {
            Database = database,
            Pooling = pooling
        }.ConnectionString;
    }

    public static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
