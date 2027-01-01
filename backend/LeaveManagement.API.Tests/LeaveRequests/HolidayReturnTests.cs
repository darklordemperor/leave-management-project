using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity.Domain;
using LeaveManagement.Leave;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Messaging;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.API.Tests.LeaveRequests;

/// <summary>A public holiday that HR adds after somebody asked for leave on that day.</summary>
public sealed class HolidayReturnTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>, IAsyncLifetime
{
    private static readonly DateOnly Monday = TestData.NextMonday();

    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Pending_and_approved_leave_gets_the_day_back_once()
    {
        var manager = await factory.AddManagerAsync();
        var (approved, half, cancelled) = (
            await factory.AddEmployeeAsync(manager), await factory.AddEmployeeAsync(manager), await factory.AddEmployeeAsync(manager));
        var approvedId = await factory.ClientFor(approved).CreateLeaveAsync(Monday, Monday.AddDays(4));
        (await factory.ClientFor(manager).PatchAsync($"/api/leave-requests/{approvedId}/approve", null)).EnsureSuccessStatusCode();
        (await factory.ClientFor(half).PostAsJsonAsync("/api/leave-requests", new
        {
            leaveType = "Annual", startDate = Monday.AddDays(1), endDate = Monday.AddDays(1), reason = "Half", halfDay = "Morning"
        })).EnsureSuccessStatusCode();
        var cancelledId = await factory.ClientFor(cancelled).CreateLeaveAsync(Monday, Monday.AddDays(4));
        (await factory.ClientFor(cancelled).PatchAsync($"/api/leave-requests/{cancelledId}/cancel", null)).EnsureSuccessStatusCode();

        var added = await AddAsync(Monday.AddDays(1));

        Assert.Equal(2, added.GetProperty("leaveAdjusted").GetInt32());
        Assert.Equal(6, (await factory.ProfileAsync(approved)).AnnualLeaveBalance);
        Assert.Equal(10, (await factory.ProfileAsync(half)).AnnualLeaveBalance);
        Assert.Equal(10, (await factory.ProfileAsync(cancelled)).AnnualLeaveBalance);
        var payload = await factory.QueryAsync(db => db.OutboxEvents
            .Where(e => e.Key == approved.Id.ToString() && e.Type == "DaysReturned").Select(e => e.Payload).SingleAsync());
        Assert.Equal(1, LeaveEvent.FromJson(payload).ReturnedDays);

        // Deleting it takes nothing away, so adding it again gives nothing
        var admin = await factory.HrAdminClientAsync();
        (await admin.DeleteAsync($"/api/public-holidays/{added.GetProperty("id").GetGuid()}")).EnsureSuccessStatusCode();
        Assert.Equal(0, (await AddAsync(Monday.AddDays(1))).GetProperty("leaveAdjusted").GetInt32());
        Assert.Equal(6, (await factory.ProfileAsync(approved)).AnnualLeaveBalance);

        // And a later cancellation gives back what is still paid
        (await factory.ClientFor(approved).PatchAsJsonAsync(
            $"/api/leave-requests/{approvedId}/request-cancellation", new { reason = "Changed" })).EnsureSuccessStatusCode();
        (await factory.ClientFor(manager).PatchAsync($"/api/leave-requests/{approvedId}/cancellation/approve", null)).EnsureSuccessStatusCode();
        Assert.Equal(10, (await factory.ProfileAsync(approved)).AnnualLeaveBalance);
    }

    [Fact]
    public async Task An_import_gives_back_the_new_working_days_only()
    {
        var employee = await factory.AddEmployeeAsync();
        await AddAsync(Monday);
        await factory.ClientFor(employee).CreateLeaveAsync(Monday, Monday.AddDays(6));
        Assert.Equal(6, (await factory.ProfileAsync(employee)).AnnualLeaveBalance);

        // Known, two new working days, and a Saturday
        var file = string.Join('\n', new[] { 0, 1, 2, 5 }.Select(day => $"{Monday.AddDays(day):yyyy-MM-dd},Holiday"));
        var admin = await factory.HrAdminClientAsync();
        var result = await (await admin.PostAsync("/api/public-holidays/import",
            new MultipartFormDataContent { { new StringContent(file, Encoding.UTF8), "file", "a.csv" } })).DataAsync();

        Assert.Equal(3, result.GetProperty("added").GetInt32());
        Assert.Equal(1, result.GetProperty("leaveAdjusted").GetInt32());
        Assert.Equal(8, (await factory.ProfileAsync(employee)).AnnualLeaveBalance);
    }

    [Fact]
    public async Task A_request_at_the_same_moment_never_pays_for_the_holiday()
    {
        var employees = new List<User>();
        for (var i = 0; i < 12; i++)
        {
            employees.Add(await factory.AddEmployeeAsync());
        }

        var work = employees.Select(employee => factory.ClientFor(employee).CreateLeaveAsync(Monday, Monday.AddDays(4))).ToList();
        await Task.WhenAll(AddAsync(Monday.AddDays(2)), Task.WhenAll(work));

        foreach (var employee in employees)
        {
            Assert.Equal(6, (await factory.ProfileAsync(employee)).AnnualLeaveBalance);
        }
    }

    [Fact]
    public void Requests_that_paid_for_weekends_get_one_day_per_holiday()
    {
        // Friday to Monday cost 4 days before weekends were free
        var old = new LeaveRequest
        {
            LeaveType = LeaveType.Annual, StartDate = new DateOnly(2026, 12, 4), EndDate = new DateOnly(2026, 12, 7), Days = 4
        };

        var holiday = new DateOnly(2026, 12, 7);
        Assert.Equal(new Dictionary<int, decimal> { [2026] = 1 }, old.DaysToReturn([holiday], new HashSet<DateOnly> { holiday }, 2026));
    }

    private async Task<JsonElement> AddAsync(DateOnly date)
    {
        var response = await (await factory.HrAdminClientAsync()).PostAsJsonAsync("/api/public-holidays", new { date, name = "New" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.DataAsync();
    }
}
