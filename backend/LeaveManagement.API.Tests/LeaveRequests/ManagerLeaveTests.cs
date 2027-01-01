using System.Net;
using System.Net.Http.Json;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity;
using LeaveManagement.Leave;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace LeaveManagement.API.Tests.LeaveRequests;

/// <summary>Managers take leave too, and HR can enter leave for everybody.</summary>
public sealed class ManagerLeaveTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>, IAsyncLifetime
{
    private static readonly DateOnly Monday = TestData.NextMonday();

    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task HR_decides_about_managers_and_nobody_else_does()
    {
        var (manager, other) = (await factory.AddManagerAsync(), await factory.AddManagerAsync());
        var employee = await factory.AddEmployeeAsync(manager);
        var client = factory.ClientFor(manager);
        var admin = await factory.HrAdminClientAsync();
        var id = await client.CreateLeaveAsync(Monday, Monday.AddDays(1));
        var ofEmployee = await factory.ClientFor(employee).CreateLeaveAsync(Monday);
        Assert.Equal(8, (await factory.ProfileAsync(manager)).AnnualLeaveBalance);

        Assert.Equal(HttpStatusCode.Forbidden, (await ApproveAsync(client, id)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ApproveAsync(factory.ClientFor(other), id)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ApproveAsync(admin, ofEmployee)).StatusCode);

        Assert.Equal([ofEmployee], await ListAsync(client, ""));
        Assert.Equal([id], await ListAsync(client, "?own=true"));
        Assert.Equal([id], await ListAsync(admin, "?withoutManager=true"));
        Assert.Equal(2, (await ListAsync(admin, "")).Count);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/leave-requests/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.UploadAsync(id, "%PDF-1.4"u8.ToArray())).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await ApproveAsync(admin, id)).StatusCode);
        Assert.Contains("HR admin approved", await factory.QueryAsync(db => db.ActivityLogs
            .Where(log => log.LeaveRequestId == id && log.Action == ActivityAction.LeaveApproved).Select(log => log.Message).SingleAsync()));

        // The team sees that the manager is away
        var calendar = await (await factory.ClientFor(employee).GetAsync(
            $"/api/team/calendar?from={Monday:yyyy-MM-dd}&to={Monday.AddDays(6):yyyy-MM-dd}")).DataAsync();
        Assert.Equal(["Annual", "Away"], calendar.GetProperty("entries").EnumerateArray()
            .Select(entry => entry.GetProperty("leaveType").GetString()).Order());
    }

    [Fact]
    public async Task A_new_manager_gets_balances_and_a_deactivated_one_loses_pending_requests()
    {
        (await factory.CreateClient().PostAsJsonAsync("/api/auth/register", new
        {
            username = "new.manager",
            password = "Blue-Kettle-42",
            registerKey = await factory.AddInvitationAsync(Identity.Contracts.UserRole.Manager),
            role = "Manager",
            firstName = "Mona",
            lastName = "New",
            department = "Ops"
        })).EnsureSuccessStatusCode();
        var manager = await factory.QueryAsync(db => db.Users.SingleAsync(user => user.Username == "new.manager"));
        Assert.Equal(5, (await factory.ProfileAsync(manager)).SickLeaveBalance);
        await factory.ClientFor(manager).CreateLeaveAsync(Monday, leaveType: "Sick");

        var admin = await factory.HrAdminClientAsync();
        var listed = (await (await admin.GetAsync("/api/admin/users?q=new.manager")).DataAsync()).GetProperty("items")[0];
        Assert.Equal("Mona", listed.GetProperty("firstName").GetString());
        Assert.Equal(4, listed.GetProperty("sickLeaveBalance").GetDecimal());

        (await admin.PatchAsJsonAsync($"/api/admin/users/{manager.Id}/status", new { isActive = false })).EnsureSuccessStatusCode();
        Assert.Equal(5, (await factory.ProfileAsync(manager)).SickLeaveBalance);
    }

    [Fact]
    public async Task HR_is_reminded_of_requests_without_a_manager()
    {
        var manager = await factory.AddManagerAsync();
        var id = await factory.ClientFor(manager).CreateLeaveAsync(Monday);
        await factory.QueryAsync(db => db.LeaveRequests.Where(r => r.Id == id).ExecuteUpdateAsync(set =>
            set.SetProperty(r => r.CreatedAt, DateTime.UtcNow.AddHours(-50))));

        var job = new LeaveRequestReminderService(
            factory.Services.GetRequiredService<IServiceScopeFactory>(), NullLogger<LeaveRequestReminderService>.Instance);
        Assert.Equal(1, await job.SendRemindersAsync(default));

        var payload = await factory.QueryAsync(db => db.OutboxEvents.Where(e => e.Type == "Reminder").Select(e => e.Payload).SingleAsync());
        Assert.Equal(IdentityModel.SeedHrAdminId, LeaveEvent.FromJson(payload).RecipientUserId);
    }

    [Fact]
    public async Task HR_enters_leave_that_is_approved_at_once_and_can_take_it_back()
    {
        var manager = await factory.AddManagerAsync(maxAwayPerDay: 1);
        var (employee, colleague) = (await factory.AddEmployeeAsync(manager), await factory.AddEmployeeAsync(manager));
        await factory.ClientFor(colleague).CreateLeaveAsync(Monday);
        var admin = await factory.HrAdminClientAsync();

        // The limit of the team does not matter, but the balance and other leave do
        var recorded = await (await RecordAsync(admin, employee.Id, Monday, Monday.AddDays(1))).DataAsync();
        var id = recorded.GetProperty("id").GetGuid();
        Assert.Equal("Approved", recorded.GetProperty("status").GetString());
        Assert.True(recorded.GetProperty("recordedByHr").GetBoolean());
        Assert.Equal(8, (await factory.ProfileAsync(employee)).AnnualLeaveBalance);
        Assert.Equal("OVERLAPPING_REQUEST", await (await RecordAsync(admin, employee.Id, Monday.AddDays(1), Monday.AddDays(2))).ErrorCodeAsync());
        Assert.Equal("INSUFFICIENT_BALANCE", await (await RecordAsync(admin, employee.Id, Monday.AddDays(2), Monday.AddDays(18))).ErrorCodeAsync());
        Assert.Equal(1, await factory.QueryAsync(db => db.ActivityLogs.CountAsync(log =>
            log.Action == ActivityAction.LeaveRecorded && log.ActorUserId == IdentityModel.SeedHrAdminId && log.LeaveRequestId == id)));

        Assert.Equal("EMPLOYEE_REQUIRED", await (await RecordAsync(admin, null, Monday, Monday)).ErrorCodeAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await RecordAsync(admin, Guid.NewGuid(), Monday, Monday)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await RecordAsync(factory.ClientFor(manager), employee.Id, Monday, Monday)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await admin.PatchAsync($"/api/leave-requests/{id}/cancel", null)).StatusCode);
        Assert.Equal(10, (await factory.ProfileAsync(employee)).AnnualLeaveBalance);
        var own = await factory.ClientFor(employee).CreateLeaveAsync(Monday.AddDays(7));
        Assert.Equal("NOT_RECORDED_BY_HR", await (await admin.PatchAsync($"/api/leave-requests/{own}/cancel", null)).ErrorCodeAsync());
    }

    private static Task<HttpResponseMessage> RecordAsync(HttpClient client, Guid? employeeId, DateOnly startDate, DateOnly endDate)
    {
        return client.PostAsJsonAsync(
            "/api/leave-requests", new { leaveType = "Annual", startDate, endDate, reason = "Called in", employeeId });
    }

    private static Task<HttpResponseMessage> ApproveAsync(HttpClient client, Guid id)
    {
        return client.PatchAsync($"/api/leave-requests/{id}/approve", null);
    }

    private static async Task<List<Guid>> ListAsync(HttpClient client, string query)
    {
        var page = await (await client.GetAsync($"/api/leave-requests{query}")).DataAsync();
        return [.. page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetGuid())];
    }
}
