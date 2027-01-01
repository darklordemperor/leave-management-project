using LeaveManagement.API.Data;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity;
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
    public async Task Leave_types_become_names_and_go_back_to_numbers()
    {
        var connectionString = await PostgresServer.CreateDatabaseAsync(migrated: false);
        await using var db = PostgresServer.NewContext(connectionString);
        await db.GetService<IMigrator>().MigrateAsync("AddTwoFactor");
        await PostgresServer.ExecuteAsync(connectionString, """
            INSERT INTO leave."LeaveRequests" ("Id", "EmployeeId", "LeaveType", "StartDate", "EndDate", "Days", "Reason", "Status",
                                               "IdempotencyKey", "CreatedAt", "UpdatedAt", "ExpiresAt")
            SELECT gen_random_uuid(), gen_random_uuid(), type, '2027-03-05', '2027-03-05', 1 + type, 'Old', 0, type, now(), now(), now()
            FROM generate_series(0, 2) type
            """);

        await db.MigrateOneAtATimeAsync();
        Assert.Equal(
            ["Annual", "Sick", "Personal"],
            await db.LeaveRequests.OrderBy(request => request.Days).Select(request => request.LeaveType).ToListAsync());

        await db.GetService<IMigrator>().MigrateAsync("AddTwoFactor");
        Assert.Equal(
            [0, 1, 2],
            await db.Database.SqlQuery<int>($"""SELECT "LeaveType" AS "Value" FROM leave."LeaveRequests" ORDER BY "Days" """).ToListAsync());
    }

    [Fact]
    public async Task Balances_get_their_year_and_managers_get_balances()
    {
        var connectionString = await PostgresServer.CreateDatabaseAsync(migrated: false);
        await using var db = PostgresServer.NewContext(connectionString);
        await db.GetService<IMigrator>().MigrateAsync("AddLeaveTypes");
        await PostgresServer.ExecuteAsync(connectionString, """
            INSERT INTO leave."LeaveTypes" ("Name", "ThaiName", "DefaultDays", "MinNoticeDays", "AttachmentThresholdDays",
                                            "CountsForTeamLimit", "IsActive", "CreatedAt")
            VALUES ('Study', 'ลาเรียน', 3, 0, 0, true, true, now());
            INSERT INTO leave."EmployeeProfiles" ("Id", "UserId", "FirstName", "LastName", "Department", "AnnualLeaveBalance",
                                                  "OtherLeaveBalances", "JoinedAt")
            VALUES (gen_random_uuid(), '00000000-0000-0000-0000-0000000000e1', 'Eve', 'Old', 'Ops', 7.5, '{"Study": 2}', '2025-06-01Z');
            INSERT INTO leave."ManagerProfiles" ("Id", "UserId", "FirstName", "LastName", "Department")
            VALUES (gen_random_uuid(), gen_random_uuid(), 'Max', 'Boss', 'Ops');
            INSERT INTO leave."YearlyRollovers" ("Id", "Year", "AnnualEntitlement", "SickEntitlement", "MaxCarryOverDays",
                                                 "EmployeesUpdated", "ExecutedByUserId", "ExecutedAt")
            VALUES (gen_random_uuid(), 2026, 10, 5, 5, 1, gen_random_uuid(), '2026-01-02Z');
            INSERT INTO leave."LeaveRequests" ("Id", "EmployeeId", "LeaveType", "StartDate", "EndDate", "Days", "Reason", "Status",
                                               "IdempotencyKey", "CreatedAt", "UpdatedAt", "ExpiresAt")
            VALUES (gen_random_uuid(), '00000000-0000-0000-0000-0000000000e1', 'Annual', '2027-03-01', '2027-03-02', 2, 'Old', 1, 'k',
                    now(), now(), now())
            """);

        await db.MigrateOneAtATimeAsync();

        var employee = await db.EmployeeProfiles.SingleAsync(profile => profile.FirstName == "Eve");
        Assert.Equal(2026, employee.BalanceYear);
        Assert.Equal(new Dictionary<int, decimal> { [2026] = 2 }, (await db.LeaveRequests.SingleAsync()).DaysByYear);
        var manager = await db.EmployeeProfiles.SingleAsync(profile => profile.FirstName == "Max");
        Assert.Equal(10, manager.AnnualLeaveBalance);
        Assert.Equal(3, manager.OtherLeaveBalances["Study"]);
        Assert.Null(manager.ManagerId);
        Assert.Equal(
            [2, 5, 7.5m],
            await db.LeaveBalanceChanges.Where(change => change.EmployeeProfileId == employee.Id)
                .Select(change => change.Days).OrderBy(days => days).ToListAsync());

        await db.GetService<IMigrator>().MigrateAsync("AddLeaveTypes");
        Assert.Equal(1, await db.Database.SqlQuery<int>($"""SELECT count(*)::int AS "Value" FROM leave."EmployeeProfiles" """).SingleAsync());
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

    [Fact]
    public async Task Entitlements_come_from_the_history_or_the_policy_and_sessions_get_their_start()
    {
        var connectionString = await PostgresServer.CreateDatabaseAsync(migrated: false);
        await using var db = PostgresServer.NewContext(connectionString);
        await db.GetService<IMigrator>().MigrateAsync("AddLeaveYears");
        await PostgresServer.ExecuteAsync(connectionString, """
            UPDATE leave."LeavePolicies" SET "DefaultAnnualDays" = 12;
            INSERT INTO leave."EmployeeProfiles" ("Id", "UserId", "FirstName", "LastName", "Department", "AnnualLeaveBalance",
                                                  "BalanceYear", "JoinedAt")
            VALUES ('00000000-0000-0000-0000-000000000001', gen_random_uuid(), 'New', 'History', 'IT', 3, 2027, now()),
                   ('00000000-0000-0000-0000-000000000002', gen_random_uuid(), 'Old', 'NoHistory', 'IT', 4, 2027, now());
            INSERT INTO leave."LeaveBalanceChanges" ("Id", "EmployeeProfileId", "Year", "LeaveType", "Days", "Reason", "ActorUserId", "CreatedAt")
            SELECT gen_random_uuid(), '00000000-0000-0000-0000-000000000001', year, type, days, reason, gen_random_uuid(), now()
            FROM (VALUES (2027, 'Annual', 7.5, 1), (2027, 'Annual', 2, 2), (2026, 'Annual', 9, 1), (2027, 'Sick', 5, 1)) v(year, type, days, reason);
            INSERT INTO identity."RefreshTokens" ("Id", "UserId", "FamilyId", "TokenHash", "ExpiresAt", "CreatedAt")
            SELECT gen_random_uuid(), (SELECT "Id" FROM identity."Users" LIMIT 1), '00000000-0000-0000-0000-000000000003', day, now(), day::timestamptz
            FROM (VALUES ('2027-01-01Z'), ('2027-01-05Z')) v(day);
            """);

        await db.MigrateOneAtATimeAsync();

        Assert.Equal(
            [7.5m, 12m], await db.EmployeeProfiles.OrderBy(p => p.AnnualLeaveBalance).Select(p => p.AnnualEntitlement).ToListAsync());
        Assert.All(
            await db.RefreshTokens.ToListAsync(),
            token => Assert.Equal(new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc), token.SessionStartedAt));
    }

    [Fact]
    public async Task Departments_become_a_list_and_an_added_compensatory_type_gets_another_name()
    {
        var connectionString = await PostgresServer.CreateDatabaseAsync(migrated: false);
        await using var db = PostgresServer.NewContext(connectionString);
        await db.GetService<IMigrator>().MigrateAsync("AddDeparturesSessionsAndRetention");
        await PostgresServer.ExecuteAsync(connectionString, """
            INSERT INTO leave."LeaveTypes" ("Name", "ThaiName", "DefaultDays", "MinNoticeDays", "AttachmentThresholdDays",
                                            "CountsForTeamLimit", "IsActive", "CreatedAt")
            VALUES ('Compensatory', 'ลาชดเชย', 3, 0, 0, true, true, now());
            INSERT INTO leave."EmployeeProfiles" ("Id", "UserId", "FirstName", "LastName", "Department", "OtherLeaveBalances",
                                                  "BalanceYear", "JoinedAt")
            SELECT gen_random_uuid(), gen_random_uuid(), 'Eve', 'Old', name, '{"Compensatory": 2}', 2027, now()
            FROM unnest(ARRAY['Sales', 'Sales', ' sales ', 'People  Team', '']) name;
            INSERT INTO leave."ManagerProfiles" ("Id", "UserId", "FirstName", "LastName", "Department")
            VALUES (gen_random_uuid(), gen_random_uuid(), 'Max', 'Boss', 'SALES')
            """);

        await db.MigrateOneAtATimeAsync();

        Assert.Equal(
            ["People Team", "Sales"],
            await db.Departments.OrderBy(department => department.NameKey).Select(department => department.Name).ToListAsync());
        Assert.Equal(3, await db.EmployeeProfiles.CountAsync(profile => profile.Department == "Sales"));
        Assert.Equal("Sales", (await db.ManagerProfiles.SingleAsync()).Department);
        Assert.Equal("Compensatory leave", (await db.LeaveTypes.SingleAsync()).Name);
        Assert.All(
            await db.EmployeeProfiles.ToListAsync(),
            profile => Assert.Equal(2, profile.OtherLeaveBalances["Compensatory leave"]));
    }
}
