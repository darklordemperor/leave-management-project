using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity;
using LeaveManagement.Leave;
using LeaveManagement.Leave.Domain;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.API.Tests.Admin;

public sealed class ApiKeyTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>, IAsyncLifetime
{
    private const string Leave = "/api/integration/leave";
    private static readonly DateOnly Monday = TestData.NextMonday();

    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task HR_adds_a_key_that_only_reads_leave_until_it_is_deleted()
    {
        var hr = await factory.HrAdminClientAsync();
        var created = await (await AddAsync(hr, " Payroll ")).DataAsync();
        var key = created.GetProperty("key").GetString()!;
        var id = created.GetProperty("apiKey").GetProperty("id").GetGuid();
        Assert.Matches("^leave_[0-9a-f]{64}$", key);

        var payroll = ClientWith(key);
        Assert.Equal(HttpStatusCode.OK, (await payroll.GetAsync(Leave)).StatusCode);
        foreach (var other in new[] { "/api/leave-requests", "/api/admin/users", "/api/admin/api-keys", "/api/my-data" })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await payroll.GetAsync(other)).StatusCode);
        }

        var list = await (await hr.GetAsync("/api/admin/api-keys")).DataAsync();
        var listed = Assert.Single(list.EnumerateArray());
        Assert.Equal("Payroll", listed.GetProperty("name").GetString());
        Assert.Equal(key[..12], listed.GetProperty("start").GetString());
        Assert.Equal(JsonValueKind.String, listed.GetProperty("lastUsedAt").ValueKind);
        Assert.DoesNotContain(key, list.GetRawText());
        Assert.NotEqual(key, (await factory.QueryAsync(db => db.ApiKeys.SingleAsync())).KeyHash);

        (await hr.DeleteAsync($"/api/admin/api-keys/{id}")).EnsureSuccessStatusCode();
        Assert.Equal("INVALID_API_KEY", await (await payroll.GetAsync(Leave)).ErrorCodeAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await hr.DeleteAsync($"/api/admin/api-keys/{id}")).StatusCode);
        Assert.Equal(
            ["HR admin added the API key Payroll.", "HR admin deleted the API key Payroll."],
            await factory.QueryAsync(db => db.ActivityLogs.OrderBy(log => log.CreatedAt).Select(log => log.Message).ToListAsync()));
    }

    [Fact]
    public async Task A_key_ends_after_its_last_day_and_wrong_ones_do_not_work()
    {
        var hr = await factory.HrAdminClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var key = (await (await AddAsync(hr, "Payroll", today)).DataAsync()).GetProperty("key").GetString()!;
        Assert.Equal(HttpStatusCode.OK, (await ClientWith(key).GetAsync(Leave)).StatusCode);

        await factory.QueryAsync(db => db.ApiKeys.ExecuteUpdateAsync(
            set => set.SetProperty(k => k.ExpiresAt, DateTime.UtcNow.AddSeconds(-1))));

        Assert.Equal("INVALID_API_KEY", await (await ClientWith(key).GetAsync(Leave)).ErrorCodeAsync());
        Assert.Equal("INVALID_API_KEY", await (await ClientWith("leave_guess").GetAsync(Leave)).ErrorCodeAsync());
        Assert.Equal("INVALID_API_KEY", await (await factory.CreateClient().GetAsync(Leave)).ErrorCodeAsync());
        // The session of an HR admin is no key
        Assert.Equal(HttpStatusCode.Unauthorized, (await hr.GetAsync(Leave)).StatusCode);
    }

    [Fact]
    public async Task Wrong_names_dates_and_too_many_keys_are_refused_and_only_HR_can_add_one()
    {
        var hr = await factory.HrAdminClientAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await AddAsync(hr, " ")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AddAsync(hr, new string('x', 101))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AddAsync(hr, "Old", new DateOnly(2026, 1, 1))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AddAsync(hr, "Never", DateOnly.MaxValue)).StatusCode);
        Assert.False(await factory.QueryAsync(db => db.ActivityLogs.AnyAsync()));

        var answers = await Task.WhenAll(Enumerable.Range(0, 22).Select(i => AddAsync(hr, $"System {i}")));
        Assert.Equal(20, answers.Count(answer => answer.StatusCode == HttpStatusCode.Created));
        Assert.Equal(20, await factory.QueryAsync(db => db.ApiKeys.CountAsync()));

        var manager = factory.ClientFor(await factory.AddManagerAsync());
        Assert.Equal(HttpStatusCode.Forbidden, (await AddAsync(manager, "Mine")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/admin/api-keys")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.DeleteAsync($"/api/admin/api-keys/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task Payroll_reads_approved_and_cancelled_leave_in_pages_and_then_only_what_changed()
    {
        var employee = await factory.AddEmployeeAsync();
        var client = factory.ClientFor(employee);
        var ids = new List<Guid>();
        for (var day = 0; day < 4; day++)
        {
            ids.Add(await client.CreateLeaveAsync(Monday.AddDays(day)));
        }

        var start = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        await SetAsync(ids[0], LeaveRequestStatus.Approved, start.AddHours(3));
        await SetAsync(ids[1], LeaveRequestStatus.Cancelled, start.AddHours(1));
        await SetAsync(ids[2], LeaveRequestStatus.Approved, start.AddHours(2));
        var hr = await factory.HrAdminClientAsync();
        var payroll = ClientWith((await (await AddAsync(hr, "Payroll")).DataAsync()).GetProperty("key").GetString()!);

        var first = await (await payroll.GetAsync($"{Leave}?limit=2")).DataAsync();
        Assert.Equal([ids[1], ids[2]], Ids(first));
        var second = await (await payroll.GetAsync($"{Leave}?limit=2&cursor={first.GetProperty("nextCursor").GetString()}")).DataAsync();
        Assert.Equal([ids[0]], Ids(second));
        Assert.Equal(JsonValueKind.Null, second.GetProperty("nextCursor").ValueKind);

        var changed = await (await payroll.GetAsync($"{Leave}?changedSince=2027-01-01T02:00:00Z")).DataAsync();
        Assert.Equal([ids[2], ids[0]], Ids(changed));
        var inDays = await (await payroll.GetAsync($"{Leave}?from={Monday.AddDays(1):yyyy-MM-dd}&to={Monday.AddDays(1):yyyy-MM-dd}")).DataAsync();
        Assert.Equal([ids[1]], Ids(inDays));
        Assert.Equal("INVALID_PAGE", await (await payroll.GetAsync($"{Leave}?limit=101")).ErrorCodeAsync());

        var leave = changed.GetProperty("items")[0];
        Assert.Equal(employee.Username, leave.GetProperty("employeeUsername").GetString());
        Assert.Equal("Approved", leave.GetProperty("status").GetString());
        Assert.Equal(1, leave.GetProperty("days").GetDecimal());
        Assert.DoesNotContain("Test leave", changed.GetRawText());
    }

    private static IEnumerable<Guid> Ids(JsonElement page)
    {
        return page.GetProperty("items").EnumerateArray().Select(leave => leave.GetProperty("id").GetGuid());
    }

    private Task<int> SetAsync(Guid id, LeaveRequestStatus status, DateTime updatedAt)
    {
        return factory.QueryAsync(db => db.LeaveRequests.Where(request => request.Id == id)
            .ExecuteUpdateAsync(set => set
                .SetProperty(request => request.Status, status)
                .SetProperty(request => request.UpdatedAt, updatedAt)));
    }

    private static Task<HttpResponseMessage> AddAsync(HttpClient client, string name, DateOnly? expiresOn = null)
    {
        return client.PostAsJsonAsync("/api/admin/api-keys", new { name, expiresOn });
    }

    private HttpClient ClientWith(string key)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", key);
        return client;
    }
}
