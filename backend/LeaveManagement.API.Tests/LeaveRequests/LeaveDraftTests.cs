using System.Net;
using System.Net.Http.Json;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Leave;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.API.Tests.LeaveRequests;

public sealed class LeaveDraftTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>, IAsyncLifetime
{
    private const string Drafts = "/api/leave-drafts";
    private static readonly DateOnly Monday = TestData.NextMonday();

    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task A_draft_can_be_incomplete_changed_and_sent_and_takes_no_days_before()
    {
        var employee = await factory.AddEmployeeAsync();
        var client = factory.ClientFor(employee);

        var created = await client.PostAsJsonAsync(Drafts, new { reason = "Trip" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.DataAsync()).GetProperty("id").GetGuid();
        var changed = await (await client.PutAsJsonAsync($"{Drafts}/{id}", new
        {
            leaveType = "Annual", startDate = Monday, endDate = Monday, halfDay = "morning", reason = "Longer trip"
        })).DataAsync();
        Assert.Equal("Morning", changed.GetProperty("halfDay").GetString());
        Assert.Equal(10, (await factory.ProfileAsync(employee)).AnnualLeaveBalance);

        // The draft stays when the request is refused
        Assert.Equal("INVALID_LEAVE_TYPE", await (await SendAsync("Nothing")).ErrorCodeAsync());
        Assert.Single((await (await client.GetAsync(Drafts)).DataAsync()).EnumerateArray());

        Assert.Equal(HttpStatusCode.Created, (await SendAsync("Annual")).StatusCode);
        Assert.Empty((await (await client.GetAsync(Drafts)).DataAsync()).EnumerateArray());
        Assert.Equal(9.5m, (await factory.ProfileAsync(employee)).AnnualLeaveBalance);

        Task<HttpResponseMessage> SendAsync(string leaveType) => client.PostAsJsonAsync("/api/leave-requests", new
        {
            leaveType, startDate = Monday, endDate = Monday, halfDay = "Morning", reason = "Longer trip", draftId = id
        });
    }

    [Fact]
    public async Task Nobody_else_can_see_change_send_or_delete_a_draft()
    {
        var owner = factory.ClientFor(await factory.AddEmployeeAsync());
        var other = factory.ClientFor(await factory.AddEmployeeAsync());
        var id = (await (await owner.PostAsJsonAsync(Drafts, new { reason = "Secret" })).DataAsync()).GetProperty("id").GetGuid();

        Assert.Empty((await (await other.GetAsync(Drafts)).DataAsync()).EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await other.PutAsJsonAsync($"{Drafts}/{id}", new { reason = "Mine" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.DeleteAsync($"{Drafts}/{id}")).StatusCode);
        (await other.PostAsJsonAsync("/api/leave-requests", new
        {
            leaveType = "Annual", startDate = Monday, endDate = Monday, reason = "Test", draftId = id
        })).EnsureSuccessStatusCode();
        Assert.Equal("Secret", (await factory.QueryAsync(db => db.LeaveDrafts.SingleAsync())).Reason);

        (await owner.DeleteAsync($"{Drafts}/{id}")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync(Drafts)).StatusCode);
    }

    [Fact]
    public async Task There_can_be_ten_and_long_or_unknown_values_are_refused()
    {
        var client = factory.ClientFor(await factory.AddManagerAsync());
        foreach (var wrong in new object[]
                 {
                     new { reason = new string('x', 1001) }, new { halfDay = "Evening" }, new { leaveType = new string('x', 41) }
                 })
        {
            Assert.Equal("INVALID_DRAFT", await (await client.PostAsJsonAsync(Drafts, wrong)).ErrorCodeAsync());
        }

        var answers = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => client.PostAsJsonAsync(Drafts, new { })));
        Assert.Equal(10, answers.Count(answer => answer.StatusCode == HttpStatusCode.Created));
        Assert.Equal("TOO_MANY_DRAFTS", await answers.First(answer => !answer.IsSuccessStatusCode).ErrorCodeAsync());

        var hr = await factory.HrAdminClientAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await hr.PostAsJsonAsync(Drafts, new { })).StatusCode);
    }
}
