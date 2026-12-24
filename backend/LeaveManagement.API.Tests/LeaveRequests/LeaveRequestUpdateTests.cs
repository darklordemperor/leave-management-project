using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Leave;

namespace LeaveManagement.API.Tests.LeaveRequests;

public sealed class LeaveRequestUpdateTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>
{
    private static readonly DateOnly Day = new(2027, 5, 3);

    [Fact]
    public async Task Employee_changes_a_pending_request_and_the_balance_follows()
    {
        var employee = await factory.AddEmployeeAsync(annual: 3, sick: 5);
        var client = factory.ClientFor(employee);
        var created = await CreateAsync(client, Day, Day.AddDays(2));

        // Longer than the balance that is left, but its own days count as free. It also overlaps only itself
        var moved = await UpdateAsync(client, created, Day.AddDays(1), Day.AddDays(3), "Annual");
        var sick = await UpdateAsync(client, await moved.DataAsync(), Day, Day.AddDays(1), "Sick");

        var data = await sick.DataAsync();
        Assert.Equal("Sick", data.GetProperty("leaveType").GetString());
        Assert.Equal("Changed", data.GetProperty("reason").GetString());
        var profile = await factory.ProfileAsync(employee);
        Assert.Equal((3, 3), (profile.AnnualLeaveBalance, profile.SickLeaveBalance));
    }

    [Fact]
    public async Task A_refused_change_leaves_request_and_balance_alone()
    {
        var employee = await factory.AddEmployeeAsync(annual: 5);
        var client = factory.ClientFor(employee);
        var created = await CreateAsync(client, Day, Day);
        await CreateAsync(client, Day.AddDays(10), Day.AddDays(10));

        var tooLong = await UpdateAsync(client, created, Day, Day.AddDays(5), "Annual");
        var overlapping = await UpdateAsync(client, created, Day.AddDays(9), Day.AddDays(10), "Annual");
        var backwards = await UpdateAsync(client, created, Day, Day.AddDays(-1), "Annual");

        Assert.Equal("INSUFFICIENT_BALANCE", await tooLong.ErrorCodeAsync());
        Assert.Equal("OVERLAPPING_REQUEST", await overlapping.ErrorCodeAsync());
        Assert.Equal("INVALID_DATE_RANGE", await backwards.ErrorCodeAsync());
        Assert.Equal(3, (await factory.ProfileAsync(employee)).AnnualLeaveBalance);
    }

    [Fact]
    public async Task A_change_based_on_an_old_version_is_refused()
    {
        var client = factory.ClientFor(await factory.AddEmployeeAsync());
        var created = await CreateAsync(client, Day, Day);
        (await UpdateAsync(client, created, Day, Day.AddDays(1), "Annual")).EnsureSuccessStatusCode();

        var stale = await UpdateAsync(client, created, Day, Day.AddDays(2), "Annual");

        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal("CONCURRENT_MODIFICATION", await stale.ErrorCodeAsync());
    }

    [Fact]
    public async Task A_manager_cannot_decide_about_a_version_that_changed_meanwhile()
    {
        var manager = await factory.AddManagerAsync();
        var client = factory.ClientFor(await factory.AddEmployeeAsync(manager));
        var managerClient = factory.ClientFor(manager);
        var seen = await CreateAsync(client, Day, Day);
        var current = await (await UpdateAsync(client, seen, Day, Day.AddDays(4), "Annual")).DataAsync();
        var url = $"/api/leave-requests/{seen.GetProperty("id").GetGuid()}";

        var approve = await managerClient.PatchAsync($"{url}/approve?version={Version(seen)}", null);
        var reject = await managerClient.PatchAsJsonAsync(
            $"{url}/reject", new { rejectionReason = "Not enough people left", version = Version(seen) });
        var approveCurrent = await managerClient.PatchAsync($"{url}/approve?version={Version(current)}", null);

        Assert.Equal("CONCURRENT_MODIFICATION", await approve.ErrorCodeAsync());
        Assert.Equal("CONCURRENT_MODIFICATION", await reject.ErrorCodeAsync());
        Assert.Equal(HttpStatusCode.OK, approveCurrent.StatusCode);
    }

    [Fact]
    public async Task Only_the_owner_changes_a_request_and_only_while_it_is_pending()
    {
        var manager = await factory.AddManagerAsync();
        var client = factory.ClientFor(await factory.AddEmployeeAsync(manager));
        var otherClient = factory.ClientFor(await factory.AddEmployeeAsync(manager));
        var managerClient = factory.ClientFor(manager);
        var created = await CreateAsync(client, Day, Day);

        Assert.Equal(HttpStatusCode.Forbidden, (await UpdateAsync(otherClient, created, Day, Day, "Annual")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await UpdateAsync(managerClient, created, Day, Day, "Annual")).StatusCode);

        var id = created.GetProperty("id").GetGuid();
        (await managerClient.PatchAsync($"/api/leave-requests/{id}/approve", null)).EnsureSuccessStatusCode();
        Assert.Equal("INVALID_STATE", await (await UpdateAsync(client, created, Day, Day, "Annual")).ErrorCodeAsync());
    }

    private static async Task<JsonElement> CreateAsync(HttpClient client, DateOnly start, DateOnly end)
    {
        return await (await client.RequestLeaveAsync(start, end)).DataAsync();
    }

    private static Task<HttpResponseMessage> UpdateAsync(
        HttpClient client, JsonElement request, DateOnly startDate, DateOnly endDate, string leaveType)
    {
        return client.PutAsJsonAsync($"/api/leave-requests/{request.GetProperty("id").GetGuid()}", new
        {
            leaveType,
            startDate,
            endDate,
            reason = "Changed",
            version = Version(request)
        });
    }

    private static uint Version(JsonElement request) => request.GetProperty("version").GetUInt32();
}
