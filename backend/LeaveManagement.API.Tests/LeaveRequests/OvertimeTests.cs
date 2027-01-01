using System.Net;
using System.Net.Http.Json;
using LeaveManagement.API.Data;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity.Domain;
using LeaveManagement.Leave;
using LeaveManagement.Leave.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace LeaveManagement.API.Tests.LeaveRequests;

public sealed class OvertimeTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>, IAsyncLifetime
{
    private static readonly DateOnly Monday = TestData.NextMonday();

    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);

    [Fact]
    public async Task Approved_overtime_gives_days_that_can_be_taken_and_come_back()
    {
        var (employee, manager) = await AddTeamAsync();
        var client = factory.ClientFor(employee);
        var id = await AskAsync(client, Today);
        Assert.Equal("INSUFFICIENT_BALANCE", await (await client.RequestLeaveAsync(Monday, leaveType: "Compensatory")).ErrorCodeAsync());

        var toDecide = await (await manager.GetAsync("/api/overtime-requests?toDecide=true")).DataAsync();
        Assert.Equal(id, Assert.Single(toDecide.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        (await manager.PatchAsync($"/api/overtime-requests/{id}/approve", null)).EnsureSuccessStatusCode();
        Assert.Equal("INVALID_STATE", await (await manager.PatchAsync($"/api/overtime-requests/{id}/approve", null)).ErrorCodeAsync());

        var balance = await (await client.GetAsync("/api/overtime-requests/balance")).DataAsync();
        Assert.Equal(1, balance.GetProperty("daysLeft").GetDecimal());
        Assert.Equal(
            Today.AddDays(90).ToString("O"), balance.GetProperty("expiring")[0].GetProperty("expiresOn").GetString());

        var leave = await client.CreateLeaveAsync(Monday, leaveType: "Compensatory");
        var profile = await factory.ProfileAsync(employee);
        Assert.Equal((0m, 10m), (profile.CompensatoryDays.Sum(day => day.DaysLeft), profile.AnnualLeaveBalance));
        (await client.PatchAsync($"/api/leave-requests/{leave}/cancel", null)).EnsureSuccessStatusCode();
        Assert.Equal(1, (await factory.ProfileAsync(employee)).CompensatoryDays.Sum(day => day.DaysLeft));
    }

    [Fact]
    public async Task Leave_after_the_days_expire_is_not_possible_and_the_job_takes_them()
    {
        var (employee, manager) = await AddTeamAsync();
        var client = factory.ClientFor(employee);
        var id = await AskAsync(client, Today, 0.5m);
        (await manager.PatchAsync($"/api/overtime-requests/{id}/approve", null)).EnsureSuccessStatusCode();

        var late = Today.AddDays(91);
        while (late.DayOfWeek is not DayOfWeek.Monday)
        {
            late = late.AddDays(1);
        }

        Assert.Equal("INSUFFICIENT_BALANCE", await (await client.RequestLeaveAsync(late, leaveType: "Compensatory")).ErrorCodeAsync());

        await ExpireAsync(Today.AddDays(90));
        Assert.Single((await factory.ProfileAsync(employee)).CompensatoryDays);
        await Task.WhenAll(ExpireAsync(Today.AddDays(91)), ExpireAsync(Today.AddDays(91)));

        var profile = await factory.ProfileAsync(employee);
        Assert.Empty(profile.CompensatoryDays);
        Assert.Null(profile.CompensatoryExpiresOn);
        var changes = await factory.QueryAsync(db => db.LeaveBalanceChanges.OrderBy(change => change.CreatedAt).ToListAsync());
        Assert.Equal(
            [(BalanceChangeReason.Overtime, 0.5m), (BalanceChangeReason.OvertimeExpired, -0.5m)],
            changes.OrderByDescending(change => change.Days).Select(change => (change.Reason, change.Days)));
    }

    [Fact]
    public async Task A_day_can_be_asked_for_once_unless_the_request_is_over()
    {
        var (employee, manager) = await AddTeamAsync();
        var client = factory.ClientFor(employee);

        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => PostAsync(client, Today, 1)));
        Assert.Single(answers, answer => answer.StatusCode == HttpStatusCode.Created);
        Assert.Equal("DUPLICATE_REQUEST", await (await PostAsync(client, Today, 1)).ErrorCodeAsync());

        var id = (await factory.QueryAsync(db => db.OvertimeRequests.SingleAsync())).Id;
        (await manager.PatchAsJsonAsync($"/api/overtime-requests/{id}/reject", new { rejectionReason = "This was not agreed" }))
            .EnsureSuccessStatusCode();
        var again = await AskAsync(client, Today);
        (await client.PatchAsync($"/api/overtime-requests/{again}/cancel", null)).EnsureSuccessStatusCode();
        await AskAsync(client, Today);
    }

    [Theory]
    [InlineData(2, 1)]
    [InlineData(-91, 1)]
    [InlineData(0, 2)]
    [InlineData(0, 0.3)]
    public async Task Only_days_that_make_sense_are_accepted(int day, double days)
    {
        var (employee, _) = await AddTeamAsync();
        var response = await PostAsync(factory.ClientFor(employee), Today.AddDays(day), (decimal)days);
        Assert.Equal("INVALID_OVERTIME", await response.ErrorCodeAsync());
    }

    [Fact]
    public async Task Only_the_manager_or_HR_without_one_decides()
    {
        var admin = await factory.HrAdminClientAsync();
        var (employee, _) = await AddTeamAsync();
        var (_, stranger) = await AddTeamAsync();
        var id = await AskAsync(factory.ClientFor(employee), Today);
        var ownId = await AskAsync(factory.ClientFor(await factory.AddEmployeeAsync()), Today);

        foreach (var client in new[] { stranger, admin, factory.ClientFor(employee) })
        {
            Assert.Equal(
                HttpStatusCode.Forbidden, (await client.PatchAsync($"/api/overtime-requests/{id}/approve", null)).StatusCode);
        }

        var toDecide = await (await admin.GetAsync("/api/overtime-requests?toDecide=true")).DataAsync();
        Assert.Equal(ownId, Assert.Single(toDecide.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        (await admin.PatchAsync($"/api/overtime-requests/{ownId}/approve", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(admin, Today, 1)).StatusCode);

        // Who leaves the company takes the open requests along
        (await admin.PatchAsJsonAsync($"/api/admin/users/{employee.Id}/status", new { isActive = false })).EnsureSuccessStatusCode();
        Assert.Equal(
            OvertimeStatus.Cancelled,
            (await factory.QueryAsync(db => db.OvertimeRequests.SingleAsync(request => request.Id == id))).Status);
    }

    private Task ExpireAsync(DateOnly day)
    {
        return new LeaveMaintenanceService(
                factory.Services.GetRequiredService<IServiceScopeFactory>(),
                factory.Services.GetRequiredService<LeaveMetrics>(),
                NullLogger<LeaveMaintenanceService>.Instance)
            .RunAsync(day.ToDateTime(new TimeOnly(3, 0), DateTimeKind.Utc), default);
    }

    private async Task<(User Employee, HttpClient Manager)> AddTeamAsync()
    {
        var manager = await factory.AddManagerAsync();
        return (await factory.AddEmployeeAsync(manager), factory.ClientFor(manager));
    }

    private static async Task<Guid> AskAsync(HttpClient client, DateOnly day, decimal days = 1)
    {
        return (await (await PostAsync(client, day, days)).DataAsync()).GetProperty("id").GetGuid();
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, DateOnly day, decimal days)
    {
        return client.PostAsJsonAsync("/api/overtime-requests", new { workedOn = day, days, reason = "Release on Saturday" });
    }
}
