using System.Net;
using System.Net.Http.Json;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Notifications;
using LeaveManagement.Shared.Messaging;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.API.Tests.LeaveRequests;

public sealed class LeaveTypeTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>, IAsyncLifetime
{
    private static readonly DateOnly Monday = TestData.NextMonday();

    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task A_new_type_gives_everybody_its_days_and_has_its_own_balance()
    {
        var admin = await factory.HrAdminClientAsync();
        var manager = await factory.AddManagerAsync();
        var employee = await factory.AddEmployeeAsync(manager);
        var client = factory.ClientFor(employee);

        var created = await (await AddTypeAsync(admin, " study  LEAVE", defaultDays: 3)).DataAsync();
        Assert.Equal("Study leave", created.GetProperty("name").GetString());
        Assert.Equal(
            ["Annual", "Sick", "Personal", "Compensatory", "Study leave"],
            (await (await client.GetAsync("/api/leave-types")).DataAsync()).EnumerateArray().Select(type => type.GetProperty("name").GetString()));

        // The name ignores upper and lower case, and the days of other types stay
        var id = await client.CreateLeaveAsync(Monday, Monday.AddDays(1), "study leave");
        Assert.Equal(1, await DaysLeftAsync(client));
        Assert.Equal(10, (await factory.ProfileAsync(employee)).AnnualLeaveBalance);

        var tooMuch = await client.RequestLeaveAsync(Monday.AddDays(2), Monday.AddDays(3), "Study leave");
        Assert.Equal("INSUFFICIENT_BALANCE", await tooMuch.ErrorCodeAsync());

        var list = await (await client.GetAsync("/api/leave-requests?leaveType=Study%20leave")).DataAsync();
        Assert.Equal("Study leave", Assert.Single(list.GetProperty("items").EnumerateArray()).GetProperty("leaveType").GetString());

        (await client.PatchAsync($"/api/leave-requests/{id}/cancel", null)).EnsureSuccessStatusCode();
        Assert.Equal(3, await DaysLeftAsync(client));
    }

    [Fact]
    public async Task A_type_without_default_days_has_no_balance()
    {
        var admin = await factory.HrAdminClientAsync();
        var client = factory.ClientFor(await factory.AddEmployeeAsync(await factory.AddManagerAsync()));
        await AddTypeAsync(admin, "Unpaid");

        var id = await client.CreateLeaveAsync(Monday, Monday.AddDays(60), "Unpaid");
        (await client.PatchAsync($"/api/leave-requests/{id}/cancel", null)).EnsureSuccessStatusCode();

        var availability = await (await client.GetAsync($"/api/leave-availability?from={Monday:O}&to={Monday:O}")).DataAsync();
        Assert.Empty(availability.GetProperty("otherDaysLeft").EnumerateObject());
    }

    [Fact]
    public async Task Notice_file_and_team_limit_follow_the_rules_of_the_type()
    {
        var admin = await factory.HrAdminClientAsync();
        var manager = await factory.AddManagerAsync(maxAwayPerDay: 1);
        var one = factory.ClientFor(await factory.AddEmployeeAsync(manager));
        var other = factory.ClientFor(await factory.AddEmployeeAsync(manager));
        await AddTypeAsync(admin, "Maternity", defaultDays: 90, notice: 100, file: 2, countsForTeamLimit: false);

        var tooLate = await one.RequestLeaveAsync(Monday, null, "Maternity");
        Assert.Equal("NOTICE_TOO_SHORT", await tooLate.ErrorCodeAsync());

        // Somebody on such leave takes no place, and needs none
        var day = Monday.AddDays(140);
        var id = await one.CreateLeaveAsync(day, day.AddDays(1), "Maternity");
        await other.CreateLeaveAsync(day);

        var refused = await factory.ClientFor(manager).PatchAsync($"/api/leave-requests/{id}/approve", null);
        Assert.Equal("ATTACHMENT_REQUIRED", await refused.ErrorCodeAsync());
    }

    [Fact]
    public async Task A_hidden_type_cannot_be_asked_for_but_a_waiting_request_keeps_it()
    {
        var admin = await factory.HrAdminClientAsync();
        var client = factory.ClientFor(await factory.AddEmployeeAsync(await factory.AddManagerAsync()));
        await AddTypeAsync(admin, "Study", defaultDays: 5);
        var waiting = await (await client.RequestLeaveAsync(Monday, null, "Study")).DataAsync();

        (await ChangeTypeAsync(admin, "Study", defaultDays: 4, isActive: false)).EnsureSuccessStatusCode();

        Assert.Equal("INVALID_LEAVE_TYPE", await (await client.RequestLeaveAsync(Monday.AddDays(1), null, "Study")).ErrorCodeAsync());
        var changed = await client.PutAsJsonAsync($"/api/leave-requests/{waiting.GetProperty("id").GetGuid()}", new
        {
            leaveType = "Study",
            startDate = Monday,
            endDate = Monday.AddDays(1),
            reason = "One day more",
            version = waiting.GetProperty("version").GetUInt32()
        });
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
    }

    [Fact]
    public async Task HR_changes_balances_and_the_rollover_starts_them_again()
    {
        var admin = await factory.HrAdminClientAsync();
        var employee = await factory.AddEmployeeAsync();
        await AddTypeAsync(admin, "Study", defaultDays: 5);

        Task<HttpResponseMessage> SetAsync(string type, decimal days) => admin.PatchAsJsonAsync(
            $"/api/admin/users/{employee.Id}/balance",
            new { annualLeaveBalance = 10, sickLeaveBalance = 5, otherLeaveBalances = new Dictionary<string, decimal> { [type] = days } });
        (await SetAsync("Study", 7.5m)).EnsureSuccessStatusCode();
        Assert.Equal(7.5m, (await factory.ProfileAsync(employee)).OtherLeaveBalances["Study"]);
        Assert.Equal("INVALID_BALANCE", await (await SetAsync("Study", 0.3m)).ErrorCodeAsync());
        Assert.Equal("INVALID_BALANCE", await (await SetAsync("Unknown", 1)).ErrorCodeAsync());

        (await admin.PostAsJsonAsync("/api/admin/rollover", new { year = TestData.BalanceYear + 1 })).EnsureSuccessStatusCode();
        Assert.Equal(5, (await factory.ProfileAsync(employee)).OtherLeaveBalances["Study"]);
    }

    [Fact]
    public async Task New_employees_start_with_the_days_of_every_type()
    {
        var admin = await factory.HrAdminClientAsync();
        await AddTypeAsync(admin, "Study", defaultDays: 5);
        await AddTypeAsync(admin, "Unpaid");
        var username = $"new.{Guid.NewGuid():N}"[..20];

        (await factory.CreateClient().PostAsJsonAsync("/api/auth/register", new
        {
            username,
            password = "Blue-Kettle-42",
            role = "Employee",
            registerKey = await factory.AddInvitationAsync(),
            firstName = "Nina",
            lastName = "New",
            department = "Engineering"
        })).EnsureSuccessStatusCode();

        var balances = await factory.QueryAsync(db => LeaveTablesOf(db)
            .Where(profile => profile.FirstName == "Nina").Select(profile => profile.OtherLeaveBalances).SingleAsync());
        Assert.Equal(new Dictionary<string, decimal> { ["Study"] = 5 }, balances);
    }

    [Fact]
    public async Task Wrong_types_are_refused_and_only_HR_manages_them()
    {
        var admin = await factory.HrAdminClientAsync();
        await AddTypeAsync(admin, "Study", defaultDays: 5);

        foreach (var (name, status, code) in new[]
        {
            ("STUDY", HttpStatusCode.Conflict, "DUPLICATE_LEAVE_TYPE"),
            ("sick", HttpStatusCode.Conflict, "DUPLICATE_LEAVE_TYPE"),
            ("Away", HttpStatusCode.Conflict, "DUPLICATE_LEAVE_TYPE"),
            ("ลาบวช", HttpStatusCode.BadRequest, "INVALID_LEAVE_TYPE"),
            ("", HttpStatusCode.BadRequest, "INVALID_LEAVE_TYPE")
        })
        {
            var refused = await AddTypeAsync(admin, name);
            Assert.Equal(status, refused.StatusCode);
            Assert.Equal(code, await refused.ErrorCodeAsync());
        }

        Assert.Equal("INVALID_LEAVE_TYPE", await (await AddTypeAsync(admin, "Other", defaultDays: 1.2m)).ErrorCodeAsync());
        Assert.Equal("BUILT_IN_LEAVE_TYPE", await (await ChangeTypeAsync(admin, "Annual", 5)).ErrorCodeAsync());
        Assert.Equal("INVALID_LEAVE_TYPE", await (await ChangeTypeAsync(admin, "Study", defaultDays: null)).ErrorCodeAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await ChangeTypeAsync(admin, "Unknown", 5)).StatusCode);

        var manager = factory.ClientFor(await factory.AddManagerAsync());
        Assert.Equal(HttpStatusCode.Forbidden, (await AddTypeAsync(manager, "Mine")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ChangeTypeAsync(manager, "Study", 5)).StatusCode);
    }

    [Fact]
    public async Task The_manager_gets_the_Thai_name_in_the_email_about_a_cancellation()
    {
        var admin = await factory.HrAdminClientAsync();
        var manager = await factory.AddManagerAsync();
        var client = factory.ClientFor(await factory.AddEmployeeAsync(manager));
        await AddTypeAsync(admin, "Study", defaultDays: 5);
        var id = await client.CreateLeaveAsync(Monday, null, "Study");
        (await factory.ClientFor(manager).PatchAsync($"/api/leave-requests/{id}/approve", null)).EnsureSuccessStatusCode();
        (await client.PatchAsJsonAsync($"/api/leave-requests/{id}/request-cancellation", new { reason = "Exam moved" })).EnsureSuccessStatusCode();

        var payloads = await factory.QueryAsync(db => db.Set<OutboxEvent>().Select(message => message.Payload).ToListAsync());
        var asked = Assert.Single(payloads.Select(LeaveEvent.FromJson), message => message.Type == LeaveEventType.CancellationRequested);
        Assert.Contains("พนักงานขอยกเลิกลาทดสอบ", NotificationEmailTemplates.Render(asked, "th")!.Value.PlainText);
    }

    private static IQueryable<Leave.Domain.EmployeeProfile> LeaveTablesOf(DbContext db) => db.Set<Leave.Domain.EmployeeProfile>();

    private static async Task<decimal> DaysLeftAsync(HttpClient client)
    {
        var availability = await (await client.GetAsync($"/api/leave-availability?from={Monday:O}&to={Monday:O}")).DataAsync();
        return availability.GetProperty("otherDaysLeft").GetProperty("Study leave").GetDecimal();
    }

    private static Task<HttpResponseMessage> AddTypeAsync(
        HttpClient client,
        string name,
        decimal? defaultDays = null,
        int notice = 0,
        decimal file = 0,
        bool countsForTeamLimit = true)
    {
        return client.PostAsJsonAsync("/api/leave-types", new
        {
            name,
            thaiName = "ลาทดสอบ",
            defaultDays,
            minNoticeDays = notice,
            attachmentThresholdDays = file,
            countsForTeamLimit
        });
    }

    private static Task<HttpResponseMessage> ChangeTypeAsync(HttpClient client, string name, decimal? defaultDays, bool isActive = true)
    {
        return client.PutAsJsonAsync($"/api/leave-types/{name}", new
        {
            thaiName = "ลาทดสอบ",
            defaultDays,
            minNoticeDays = 0,
            attachmentThresholdDays = 0,
            countsForTeamLimit = true,
            isActive
        });
    }
}
