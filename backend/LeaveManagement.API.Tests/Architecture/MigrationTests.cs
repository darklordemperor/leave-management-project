using LeaveManagement.API.Data;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Leave;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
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
    public async Task Requests_from_before_weekends_were_free_keep_what_they_cost()
    {
        var connectionString = await PostgresServer.CreateDatabaseAsync(migrated: false);
        await using var db = PostgresServer.NewContext(connectionString);
        await db.GetService<IMigrator>().MigrateAsync("AddTeamLeaveLimit");
        // Friday to Monday
        await PostgresServer.ExecuteAsync(connectionString, """
            INSERT INTO leave."LeaveRequests" ("Id", "EmployeeId", "LeaveType", "StartDate", "EndDate", "Reason", "Status",
                                               "IdempotencyKey", "CreatedAt", "UpdatedAt", "ExpiresAt")
            VALUES (gen_random_uuid(), gen_random_uuid(), 0, '2027-03-05', '2027-03-08', 'Old', 0, 'old', now(), now(), now())
            """);

        await db.MigrateOneAtATimeAsync();

        Assert.Equal(4, await db.LeaveRequests.Select(request => request.Days).SingleAsync());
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
