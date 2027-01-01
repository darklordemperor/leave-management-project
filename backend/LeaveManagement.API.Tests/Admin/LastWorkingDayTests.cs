using System.Net;
using System.Net.Http.Json;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity;
using LeaveManagement.Identity.Domain;
using LeaveManagement.Leave;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace LeaveManagement.API.Tests.Admin;

public sealed class LastWorkingDayTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>
{
    private static readonly DateOnly Monday = TestData.NextMonday();

    [Fact]
    public async Task Later_leave_is_cancelled_or_shortened_and_no_more_is_possible()
    {
        var employee = await factory.AddEmployeeAsync(await factory.AddManagerAsync());
        var client = factory.ClientFor(employee);
        var before = await client.CreateLeaveAsync(Monday);
        var across = await client.CreateLeaveAsync(Monday.AddDays(1), Monday.AddDays(4), "Sick");
        var after = await client.CreateLeaveAsync(Monday.AddDays(7), leaveType: "Sick");
        var lastDay = Monday.AddDays(2);

        var result = await (await SetAsync(employee, lastDay)).DataAsync();

        Assert.Equal(1, result.GetProperty("cancelledRequests").GetInt32());
        Assert.Equal(1, result.GetProperty("shortenedRequests").GetInt32());
        var requests = await factory.QueryAsync(db =>
            db.LeaveRequests.Where(r => r.EmployeeId == employee.Id).ToDictionaryAsync(r => r.Id));
        Assert.Equal(LeaveRequestStatus.Pending, requests[before].Status);
        Assert.Equal(LeaveRequestStatus.Cancelled, requests[after].Status);
        Assert.Equal((lastDay, 2m), (requests[across].EndDate, requests[across].Days));
        var profile = await factory.ProfileAsync(employee);
        Assert.Equal(3, profile.SickLeaveBalance);
        var events = await factory.QueryAsync(db => db.OutboxEvents
            .Where(m => m.Key == employee.Id.ToString()).Select(m => m.Type).ToListAsync());
        Assert.Contains(nameof(LeaveEventType.CancelledAfterLastDay), events);
        Assert.Contains(nameof(LeaveEventType.ShortenedToLastDay), events);

        Assert.Equal(
            "AFTER_LAST_WORKING_DAY", await (await client.RequestLeaveAsync(lastDay.AddDays(1), leaveType: "Sick")).ErrorCodeAsync());
        var user = (await (await (await factory.HrAdminClientAsync()).GetAsync($"/api/admin/users?search={employee.Username}"))
            .DataAsync()).GetProperty("items")[0];
        Assert.Equal(lastDay.ToString("yyyy-MM-dd"), user.GetProperty("lastWorkingDay").GetString());
        Assert.Equal(profile.LeavingDaysTooMany, user.GetProperty("annualDaysTooMany").GetDecimal());
    }

    [Fact]
    public async Task The_account_closes_when_the_day_is_over_and_not_before()
    {
        var manager = await factory.AddManagerAsync();
        var replacement = await factory.AddManagerAsync();
        var member = await factory.AddEmployeeAsync(manager);
        var lonely = await factory.AddManagerAsync();
        var left = await factory.AddEmployeeAsync(lonely);
        (await SetAsync(manager, Monday, replacement.Username)).EnsureSuccessStatusCode();
        (await SetAsync(lonely, Monday)).EnsureSuccessStatusCode();
        var duringTheDay = Monday.ToDateTime(new TimeOnly(23, 59), DateTimeKind.Utc);

        await NewJob().RunAsync(duringTheDay, default);
        Assert.True(await IsActiveAsync(manager));

        await Task.WhenAll(
            NewJob().RunAsync(duringTheDay.AddMinutes(1), default), NewJob().RunAsync(duringTheDay.AddMinutes(1), default));

        Assert.False(await IsActiveAsync(manager));
        Assert.False(await IsActiveAsync(lonely));
        Assert.Equal(replacement.Id, (await factory.ProfileAsync(member)).ManagerId);
        // HR decides about a team that nobody takes over
        Assert.Null((await factory.ProfileAsync(left)).ManagerId);
        Assert.Equal(1, await factory.QueryAsync(db => db.ActivityLogs.CountAsync(log =>
            log.Action == ActivityAction.UserDeactivated && log.Message.Contains(manager.Username))));

        // Who comes back stays
        (await (await factory.HrAdminClientAsync()).PatchAsJsonAsync($"/api/admin/users/{manager.Id}/status", new { isActive = true }))
            .EnsureSuccessStatusCode();
        await NewJob().RunAsync(duringTheDay.AddDays(1), default);
        Assert.True(await IsActiveAsync(manager));
        Assert.Null((await factory.ProfileAsync(manager)).LastWorkingDay);
    }

    [Fact]
    public async Task Only_hr_sets_it_for_today_or_later()
    {
        var employee = await factory.AddEmployeeAsync();
        var manager = await factory.AddManagerAsync();
        var yesterday = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1);

        Assert.Equal("INVALID_LAST_WORKING_DAY", await (await SetAsync(employee, yesterday)).ErrorCodeAsync());
        Assert.Equal("INVALID_LAST_WORKING_DAY", await (await SetAsync(manager, Monday, manager.Username)).ErrorCodeAsync());
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await factory.ClientFor(manager).PatchAsJsonAsync(
                $"/api/admin/users/{employee.Id}/last-working-day", new { lastWorkingDay = Monday })).StatusCode);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await (await factory.HrAdminClientAsync()).PatchAsJsonAsync(
                $"/api/admin/users/{Guid.NewGuid()}/last-working-day", new { lastWorkingDay = Monday })).StatusCode);

        (await SetAsync(employee, Monday)).EnsureSuccessStatusCode();
        (await SetAsync(employee, null)).EnsureSuccessStatusCode();
        Assert.Equal(10, (await factory.ProfileAsync(employee)).AnnualLeaveBalance);
    }

    private async Task<HttpResponseMessage> SetAsync(User user, DateOnly? lastWorkingDay, string? replacement = null)
    {
        return await (await factory.HrAdminClientAsync()).PatchAsJsonAsync(
            $"/api/admin/users/{user.Id}/last-working-day",
            new { lastWorkingDay, replacementManagerUsername = replacement });
    }

    private Task<bool> IsActiveAsync(User user)
    {
        return factory.QueryAsync(db => db.Users.Where(u => u.Id == user.Id).Select(u => u.IsActive).SingleAsync());
    }

    private LeaveMaintenanceService NewJob()
    {
        return new LeaveMaintenanceService(
            factory.Services.GetRequiredService<IServiceScopeFactory>(),
            factory.Services.GetRequiredService<LeaveMetrics>(),
            NullLogger<LeaveMaintenanceService>.Instance);
    }
}
