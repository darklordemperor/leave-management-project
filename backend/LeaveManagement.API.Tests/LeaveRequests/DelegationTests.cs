using System.Net;
using System.Net.Http.Json;
using LeaveManagement.API.Tests.Infrastructure;

namespace LeaveManagement.API.Tests.LeaveRequests;

public sealed class DelegationTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);

    [Fact]
    public async Task A_delegate_approves_until_the_delegation_is_revoked()
    {
        var manager = await factory.AddManagerAsync();
        var stand = await factory.AddManagerAsync();
        var employee = factory.ClientFor(await factory.AddEmployeeAsync(manager));
        var managerClient = factory.ClientFor(manager);
        var standIn = factory.ClientFor(stand);
        var monday = TestData.NextMonday();
        var first = await employee.CreateLeaveAsync(monday);
        var second = await employee.CreateLeaveAsync(monday.AddDays(1));

        Assert.Equal(HttpStatusCode.Forbidden, (await standIn.PatchAsync($"/api/leave-requests/{first}/approve", null)).StatusCode);

        var created = await DelegateAsync(managerClient, stand.Username, Today.AddDays(-1), Today.AddDays(5));
        var id = (await created.DataAsync()).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await standIn.PatchAsync($"/api/leave-requests/{first}/approve", null)).StatusCode);

        (await managerClient.DeleteAsync($"/api/team/delegations/{id}")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await standIn.PatchAsync($"/api/leave-requests/{second}/approve", null)).StatusCode);
    }

    [Fact]
    public async Task A_delegation_to_oneself_or_backwards_in_time_is_refused()
    {
        var manager = await factory.AddManagerAsync();
        var other = await factory.AddManagerAsync();
        var client = factory.ClientFor(manager);

        Assert.Equal(HttpStatusCode.BadRequest, (await DelegateAsync(client, manager.Username, Today, Today)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await DelegateAsync(client, other.Username, Today, Today.AddDays(-1))).StatusCode);
    }

    private static Task<HttpResponseMessage> DelegateAsync(HttpClient client, string username, DateOnly start, DateOnly end)
    {
        return client.PostAsJsonAsync("/api/team/delegations", new { delegateUsername = username, startDate = start, endDate = end });
    }
}
