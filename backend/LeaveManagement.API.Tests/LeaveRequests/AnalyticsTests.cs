using System.Net;
using System.Text.Json;
using LeaveManagement.API.Tests.Infrastructure;

namespace LeaveManagement.API.Tests.LeaveRequests;

public sealed class AnalyticsTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>
{
    [Fact]
    public async Task HR_sees_everybody_and_a_manager_only_the_own_team()
    {
        await factory.ResetDatabaseAsync();
        var manager = await factory.AddManagerAsync();
        var other = await factory.AddManagerAsync();
        var monday = TestData.NextMonday();
        var own = await factory.ClientFor(await factory.AddEmployeeAsync(manager)).CreateLeaveAsync(monday);
        await factory.ClientFor(await factory.AddEmployeeAsync(other)).CreateLeaveAsync(monday, leaveType: "Sick");
        await factory.ClientFor(await factory.AddEmployeeAsync()).CreateLeaveAsync(monday, leaveType: "Personal");
        (await factory.ClientFor(manager).PatchAsync($"/api/leave-requests/{own}/approve", null)).EnsureSuccessStatusCode();

        var all = await SummaryAsync(await factory.HrAdminClientAsync(), monday.Year);
        Assert.Equal(3, all.GetProperty("totalRequests").GetInt32());
        Assert.Equal(3, all.GetProperty("byType").GetArrayLength());

        var team = await SummaryAsync(factory.ClientFor(manager), monday.Year);
        Assert.Equal(1, team.GetProperty("totalRequests").GetInt32());
        Assert.Equal(1, team.GetProperty("approvedRequests").GetInt32());
        Assert.Equal("Annual", Assert.Single(team.GetProperty("byType").EnumerateArray()).GetProperty("leaveType").GetString());
    }

    [Fact]
    public async Task Employees_have_no_access()
    {
        var client = factory.ClientFor(await factory.AddEmployeeAsync());

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/analytics/summary")).StatusCode);
    }

    private static async Task<JsonElement> SummaryAsync(HttpClient client, int year)
    {
        return await (await client.GetAsync($"/api/admin/analytics/summary?year={year}")).DataAsync();
    }
}
