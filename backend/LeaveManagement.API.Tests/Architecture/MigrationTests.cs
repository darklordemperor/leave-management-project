using LeaveManagement.API.Data;
using LeaveManagement.API.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LeaveManagement.API.Tests.Architecture;

public sealed class MigrationTests
{
    [Fact]
    public async Task Instances_that_start_together_migrate_a_new_database_once()
    {
        var connectionString = await PostgresServer.CreateDatabaseAsync(migrated: false);

        await Task.WhenAll(Enumerable.Range(0, 4).Select(async _ =>
        {
            await using var db = PostgresServer.NewContext(connectionString);
            await db.MigrateOneAtATimeAsync();
        }));

        await using var check = PostgresServer.NewContext(connectionString);
        Assert.Empty(await check.Database.GetPendingMigrationsAsync());
    }

    [Fact]
    public async Task A_database_user_with_the_name_of_a_schema_can_start_the_API_again()
    {
        var connectionString = await PostgresServer.CreateDatabaseAsync(migrated: false);
        await PostgresServer.ExecuteAsync(connectionString, "CREATE ROLE leave LOGIN SUPERUSER PASSWORD 'leave'");
        connectionString = new NpgsqlConnectionStringBuilder(connectionString)
        {
            Username = "leave",
            Password = "leave"
        }.ConnectionString;

        for (var start = 0; start < 2; start++)
        {
            await using var db = PostgresServer.NewContext(connectionString);
            await db.MigrateOneAtATimeAsync();
        }
    }
}
