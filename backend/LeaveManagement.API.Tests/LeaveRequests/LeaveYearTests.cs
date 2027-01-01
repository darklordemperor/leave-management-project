using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity.Domain;
using LeaveManagement.Leave;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.API.Tests.LeaveRequests;

public sealed class LeaveYearTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>, IAsyncLifetime
{
    private static readonly int Year = TestData.BalanceYear;

    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Leave_over_new_year_is_paid_and_returned_by_both_years()
    {
        var manager = await factory.AddManagerAsync();
        var employee = await factory.AddEmployeeAsync(manager);
        var client = factory.ClientFor(employee);
        // The last and the first working days
        var (last, first) = (new DateOnly(Year, 12, 31), new DateOnly(Year + 1, 1, 1));
        while (last.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) last = last.AddDays(-1);
        while (first.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) first = first.AddDays(1);

        var id = await client.CreateLeaveAsync(last, first);

        var availability = await (await client.GetAsync(
            $"/api/leave-availability?from={Year}-06-01&to={Year + 1}-03-01")).DataAsync();
        Assert.Equal(Year, availability.GetProperty("balanceYear").GetInt32());
        Assert.Equal(9, availability.GetProperty("annualDaysLeft").GetDecimal());
        var next = Assert.Single(availability.GetProperty("upcomingYears").EnumerateArray());
        Assert.Equal(9, next.GetProperty("annualDaysLeft").GetDecimal());

        Assert.Equal(HttpStatusCode.OK, (await RolloverAsync(Year + 1)).StatusCode);
        Assert.Equal(14, (await factory.ProfileAsync(employee)).AnnualLeaveBalance);

        // Back to 10 and 10 days, and still 5 are carried over
        (await client.PatchAsync($"/api/leave-requests/{id}/cancel", null)).EnsureSuccessStatusCode();
        var profile = await factory.ProfileAsync(employee);
        Assert.Equal(15, profile.AnnualLeaveBalance);
        Assert.Equal(10, profile.LastYear!.DaysLeft["Annual"]);
    }

    [Fact]
    public async Task A_rollover_is_refused_while_somebody_booked_more_than_the_year_gets()
    {
        var employee = await factory.AddEmployeeAsync(annual: 0, firstName: "Booked");
        await factory.ClientFor(employee).CreateLeaveAsync(new DateOnly(Year + 1, 3, 1), new DateOnly(Year + 1, 3, 9));

        var refused = await RolloverAsync(Year + 1, annual: 3);

        Assert.Equal("LEAVE_ALREADY_BOOKED", await refused.ErrorCodeAsync());
        Assert.Contains("Booked Employee", await refused.Content.ReadAsStringAsync());
        Assert.Equal(Year, (await factory.ProfileAsync(employee)).BalanceYear);
        Assert.Equal(HttpStatusCode.OK, (await RolloverAsync(Year + 1)).StatusCode);
    }

    [Fact]
    public async Task Who_registers_after_the_rollover_has_both_years_and_no_rollover_twice()
    {
        Assert.Equal(HttpStatusCode.OK, (await RolloverAsync(DateTime.UtcNow.Year + 1)).StatusCode);
        (await factory.CreateClient().PostAsJsonAsync("/api/auth/register", new
        {
            username = "late.joiner",
            password = "Blue-Kettle-42",
            registerKey = await factory.AddInvitationAsync(),
            role = "Employee",
            firstName = "Late",
            lastName = "Joiner",
            department = "Ops"
        })).EnsureSuccessStatusCode();

        var profile = await factory.QueryAsync(db => db.EmployeeProfiles.SingleAsync(p => p.FirstName == "Late"));

        Assert.Equal(DateTime.UtcNow.Year + 1, profile.BalanceYear);
        Assert.Equal(DateTime.UtcNow.Year, profile.LastYear!.Year);
        Assert.Equal(10 + Math.Min(5, profile.LastYear.DaysLeft["Annual"]), profile.AnnualLeaveBalance);

        var earlier = await (await RolloverAsync(DateTime.UtcNow.Year)).DataAsync();
        Assert.Equal(0, earlier.GetProperty("employeesUpdated").GetInt32());
    }

    [Fact]
    public async Task The_history_shows_every_change_to_the_owner_and_to_HR()
    {
        var manager = await factory.AddManagerAsync();
        var employee = await factory.AddEmployeeAsync(manager);
        var client = factory.ClientFor(employee);
        var admin = await factory.HrAdminClientAsync();
        var created = await (await client.RequestLeaveAsync(TestData.NextMonday())).DataAsync();
        var id = created.GetProperty("id").GetGuid();

        // Only the reason changes, which is no change of the balance
        (await client.PutAsJsonAsync($"/api/leave-requests/{id}", new
        {
            leaveType = "Annual",
            startDate = TestData.NextMonday(),
            endDate = TestData.NextMonday(),
            reason = "Another reason",
            version = created.GetProperty("version").GetUInt32()
        })).EnsureSuccessStatusCode();
        (await factory.ClientFor(manager).PatchAsJsonAsync(
            $"/api/leave-requests/{id}/reject", new { rejectionReason = "Too busy this week" })).EnsureSuccessStatusCode();
        (await admin.PatchAsJsonAsync(
            $"/api/admin/users/{employee.Id}/balance", new { annualLeaveBalance = 12, sickLeaveBalance = 5 })).EnsureSuccessStatusCode();

        var lines = await HistoryAsync(client, "");
        Assert.Equal(
            ["AdjustedByHr 2 12 hradmin", $"LeaveReturned 1 10 {manager.Username}", $"LeaveTaken -1 9 {employee.Username}"],
            lines.Select(line => string.Join(' ',
                line.GetProperty("reason").GetString(),
                line.GetProperty("days").GetDecimal().ToString("0.#"),
                line.GetProperty("daysLeft").GetDecimal().ToString("0.#"),
                line.GetProperty("actorUsername").GetString())));
        Assert.Equal(3, (await HistoryAsync(admin, $"?employeeId={employee.Id}")).Count);

        var first = await (await client.GetAsync("/api/leave-balance/history?limit=2")).DataAsync();
        var cursor = Uri.EscapeDataString(first.GetProperty("nextCursor").GetString()!);
        Assert.Equal("LeaveTaken", Assert.Single(await HistoryAsync(client, $"?limit=2&cursor={cursor}")).GetProperty("reason").GetString());

        Assert.Equal(HttpStatusCode.Forbidden, (await factory.ClientFor(manager).GetAsync(
            $"/api/leave-balance/history?employeeId={employee.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/leave-balance/history")).StatusCode);
    }

    private static async Task<List<JsonElement>> HistoryAsync(HttpClient client, string query)
    {
        var page = await (await client.GetAsync($"/api/leave-balance/history{query}")).DataAsync();
        return [.. page.GetProperty("items").EnumerateArray()];
    }

    private async Task<HttpResponseMessage> RolloverAsync(int year, decimal annual = 10)
    {
        return await (await factory.HrAdminClientAsync()).PostAsJsonAsync(
            "/api/admin/rollover", new { year, annualEntitlement = annual, sickEntitlement = 5, maxCarryOverDays = 5 });
    }
}
