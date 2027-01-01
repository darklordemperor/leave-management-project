using System.Net;
using System.Net.Http.Json;
using LeaveManagement.API.Data;
using LeaveManagement.API.Tests.Infrastructure;

namespace LeaveManagement.API.Tests.LeaveRequests;

public sealed class BlockedPeriodTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>, IAsyncLifetime
{
    private static readonly DateOnly Monday = TestData.NextMonday();

    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Nobody_asks_for_leave_on_blocked_days_but_sick_leave_and_HR_are_free()
    {
        var admin = await factory.HrAdminClientAsync();
        var employee = await factory.AddEmployeeAsync(await factory.AddManagerAsync());
        var client = factory.ClientFor(employee);
        await BlockAsync(admin, Monday.AddDays(2), Monday.AddDays(3));

        var refused = await client.RequestLeaveAsync(Monday, Monday.AddDays(4));
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal("LEAVE_BLOCKED", await refused.ErrorCodeAsync());
        Assert.Contains($"{Monday.AddDays(2):yyyy-MM-dd}: Stock-taking", await refused.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.Created, (await client.RequestLeaveAsync(Monday, Monday.AddDays(1))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await client.RequestLeaveAsync(Monday.AddDays(2), leaveType: "Sick")).StatusCode);
        var byHr = await admin.PostAsJsonAsync("/api/leave-requests", new
        {
            employeeId = employee.Id,
            leaveType = "Annual",
            startDate = Monday.AddDays(3),
            endDate = Monday.AddDays(3),
            reason = "Agreed by phone"
        });
        Assert.True(byHr.IsSuccessStatusCode, await byHr.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_period_for_one_department_leaves_the_others_alone()
    {
        var admin = await factory.HrAdminClientAsync();
        var client = factory.ClientFor(await factory.AddEmployeeAsync());
        await BlockAsync(admin, Monday, Monday, "Sales");

        Assert.Empty((await (await client.GetAsync("/api/blocked-periods")).DataAsync()).EnumerateArray());
        Assert.Equal(HttpStatusCode.Created, (await client.RequestLeaveAsync(Monday)).StatusCode);

        var id = await BlockAsync(admin, Monday.AddDays(1), Monday.AddDays(1), "Engineering");
        Assert.Single((await (await client.GetAsync("/api/blocked-periods")).DataAsync()).EnumerateArray());
        Assert.Equal("LEAVE_BLOCKED", await (await client.RequestLeaveAsync(Monday.AddDays(1))).ErrorCodeAsync());

        (await admin.DeleteAsync($"/api/blocked-periods/{id}")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Created, (await client.RequestLeaveAsync(Monday.AddDays(1))).StatusCode);
    }

    [Fact]
    public async Task Leave_from_before_may_get_shorter_but_not_move_to_blocked_days()
    {
        var admin = await factory.HrAdminClientAsync();
        var client = factory.ClientFor(await factory.AddEmployeeAsync());
        var id = await client.CreateLeaveAsync(Monday, Monday.AddDays(2));
        await BlockAsync(admin, Monday, Monday.AddDays(4));

        Assert.Equal(HttpStatusCode.OK, (await UpdateAsync(Monday, Monday.AddDays(1))).StatusCode);
        Assert.Equal("LEAVE_BLOCKED", await (await UpdateAsync(Monday, Monday.AddDays(3))).ErrorCodeAsync());

        async Task<HttpResponseMessage> UpdateAsync(DateOnly start, DateOnly end)
        {
            var version = (await (await client.GetAsync($"/api/leave-requests/{id}")).DataAsync()).GetProperty("version").GetUInt32();
            return await client.PutAsJsonAsync(
                $"/api/leave-requests/{id}",
                new { leaveType = "Annual", startDate = start, endDate = end, reason = "Changed", version });
        }
    }

    [Fact]
    public async Task Only_HR_adds_periods_and_only_sensible_ones()
    {
        var admin = await factory.HrAdminClientAsync();
        var manager = factory.ClientFor(await factory.AddManagerAsync());

        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(manager, Monday, Monday, "Stock-taking")).StatusCode);
        Assert.Equal("INVALID_BLOCKED_PERIOD", await (await PostAsync(admin, Monday, Monday.AddDays(-1), "Backwards")).ErrorCodeAsync());
        Assert.Equal("INVALID_BLOCKED_PERIOD", await (await PostAsync(admin, Monday, Monday, " ")).ErrorCodeAsync());
    }

    private static async Task<Guid> BlockAsync(HttpClient admin, DateOnly start, DateOnly end, string? department = null)
    {
        return (await (await PostAsync(admin, start, end, "Stock-taking", department)).DataAsync()).GetProperty("id").GetGuid();
    }

    private static Task<HttpResponseMessage> PostAsync(
        HttpClient client, DateOnly start, DateOnly end, string reason, string? department = null)
    {
        return client.PostAsJsonAsync("/api/blocked-periods", new { startDate = start, endDate = end, department, reason });
    }
}
