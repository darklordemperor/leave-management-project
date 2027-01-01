using System.Net;
using System.Net.Http.Json;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity.Domain;
using LeaveManagement.Leave;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.API.Tests.LeaveRequests;

/// <summary>Other working days than Monday to Friday, several approvals at once, and the preview of a rollover.</summary>
public sealed class WorkingWeekAndBulkTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>
{
    private static readonly DateOnly Monday = TestData.NextMonday();

    [Fact]
    public async Task Leave_costs_only_the_working_days_of_the_person_and_keeps_its_price()
    {
        var employee = await factory.AddEmployeeAsync();
        var client = factory.ClientFor(employee);
        var old = await client.CreateLeaveAsync(Monday, Monday.AddDays(6));
        (await SetDaysAsync(employee, "Monday", "Saturday")).EnsureSuccessStatusCode();
        await client.CreateLeaveAsync(Monday.AddDays(7), Monday.AddDays(13));
        Assert.Equal(3, (await factory.ProfileAsync(employee)).AnnualLeaveBalance);

        // Wednesday for the old request, which was counted with it, and Saturday for the new one
        var hr = await factory.HrAdminClientAsync();
        foreach (var (day, changed) in new[] { (Monday.AddDays(2), 1), (Monday.AddDays(5), 0), (Monday.AddDays(9), 0), (Monday.AddDays(12), 1) })
        {
            var holiday = await (await hr.PostAsJsonAsync("/api/public-holidays", new { date = day, name = "Test" })).DataAsync();
            Assert.Equal(changed, holiday.GetProperty("leaveAdjusted").GetInt32());
        }

        Assert.Equal(5, (await factory.ProfileAsync(employee)).AnnualLeaveBalance);
        Assert.Equal(4, await factory.QueryAsync(db => db.LeaveRequests.Where(r => r.Id == old).Select(r => r.Days).SingleAsync()));
        var availability = await (await client.GetAsync($"/api/leave-availability?from={Monday:yyyy-MM-dd}&to={Monday.AddDays(6):yyyy-MM-dd}")).DataAsync();
        Assert.Equal(["Monday", "Saturday"], availability.GetProperty("workingDays").EnumerateArray().Select(day => day.GetString()));
    }

    [Fact]
    public async Task Working_days_need_hr_and_real_days()
    {
        var employee = await factory.AddEmployeeAsync();

        Assert.Equal("INVALID_WORKING_DAYS", await (await SetDaysAsync(employee)).ErrorCodeAsync());
        Assert.Equal("INVALID_WORKING_DAYS", await (await SetDaysAsync(employee, "Someday")).ErrorCodeAsync());
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await factory.ClientFor(employee).PatchAsJsonAsync(
                $"/api/admin/users/{employee.Id}/working-days", new { workingDays = new[] { "Monday" } })).StatusCode);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await (await factory.HrAdminClientAsync()).PatchAsJsonAsync(
                $"/api/admin/users/{Guid.NewGuid()}/working-days", new { workingDays = new[] { "Monday" } })).StatusCode);
    }

    [Fact]
    public async Task Several_approvals_have_a_result_each()
    {
        var manager = await factory.AddManagerAsync();
        var employee = await factory.AddEmployeeAsync(manager);
        var client = factory.ClientFor(employee);
        var good = await client.CreateLeaveAsync(Monday.AddDays(14));
        var changed = await client.CreateLeaveAsync(Monday.AddDays(15));
        var stranger = await factory.ClientFor(await factory.AddEmployeeAsync()).CreateLeaveAsync(Monday.AddDays(14));
        var versions = await factory.QueryAsync(db => db.LeaveRequests.ToDictionaryAsync(r => r.Id, r => r.Version));
        var deciding = factory.ClientFor(manager);

        var results = (await (await deciding.PostAsJsonAsync("/api/leave-requests/approve", new
        {
            requests = new[]
            {
                new { id = changed, version = versions[changed] + 1 },
                new { id = stranger, version = versions[stranger] },
                new { id = Guid.NewGuid(), version = 1u },
                new { id = good, version = versions[good] },
                new { id = good, version = versions[good] }
            }
        })).DataAsync()).EnumerateArray().ToList();

        Assert.Equal(
            ["CONCURRENT_MODIFICATION", "FORBIDDEN", "NOT_FOUND", null],
            results.Select(result => result.GetProperty("code").GetString()));
        Assert.Equal([false, false, false, true], results.Select(result => result.GetProperty("approved").GetBoolean()));
        var statuses = await factory.QueryAsync(db => db.LeaveRequests
            .Where(r => r.Status == LeaveRequestStatus.Approved && r.StartDate >= Monday.AddDays(14)).Select(r => r.Id).ToListAsync());
        Assert.Equal([good], statuses);

        Assert.Equal(HttpStatusCode.Forbidden, (await ApproveAsync(client, 1)).StatusCode);
        Assert.Equal("INVALID_SELECTION", await (await ApproveAsync(deciding, 0)).ErrorCodeAsync());
        Assert.Equal("INVALID_SELECTION", await (await ApproveAsync(deciding, 101)).ErrorCodeAsync());

        static Task<HttpResponseMessage> ApproveAsync(HttpClient client, int count) => client.PostAsJsonAsync(
            "/api/leave-requests/approve",
            new { requests = Enumerable.Range(0, count).Select(_ => new { id = Guid.NewGuid(), version = 1 }) });
    }

    [Fact]
    public async Task The_preview_shows_what_the_rollover_does_and_changes_nothing()
    {
        var year = TestData.BalanceYear + 1;
        var employee = await factory.AddEmployeeAsync(annual: 8, firstName: "Preview");
        var conflict = await factory.AddEmployeeAsync(firstName: "Zoe");
        await factory.QueryAsync(async db =>
        {
            var profile = await db.EmployeeProfiles.SingleAsync(p => p.UserId == conflict.Id);
            profile.AnnualLeaveBalance = 0;
            profile.TakenAhead[year] = new() { [LeaveType.Annual] = 12 };
            return await db.SaveChangesAsync();
        });
        var hr = await factory.HrAdminClientAsync();
        var request = new { year, annualEntitlement = 10, sickEntitlement = 5, maxCarryOverDays = 5 };

        var preview = await (await hr.PostAsJsonAsync("/api/admin/rollover/preview", request)).DataAsync();

        Assert.False(preview.GetProperty("alreadyCompleted").GetBoolean());
        var people = preview.GetProperty("people").EnumerateArray().ToList();
        Assert.Equal("Zoe Employee", people[0].GetProperty("name").GetString());
        Assert.Equal(["Annual"], people[0].GetProperty("conflicts").EnumerateArray().Select(type => type.GetString()));
        Assert.Equal(-2, people[0].GetProperty("newAnnualDays").GetDecimal());
        var row = people.Single(person => person.GetProperty("userId").GetGuid() == employee.Id);
        Assert.Equal(
            (8m, 5m, 3m, 15m),
            (row.GetProperty("annualDaysNow").GetDecimal(), row.GetProperty("carriedOverDays").GetDecimal(),
                row.GetProperty("lostDays").GetDecimal(), row.GetProperty("newAnnualDays").GetDecimal()));
        Assert.Equal(8, (await factory.ProfileAsync(employee)).AnnualLeaveBalance);
        Assert.Equal("LEAVE_ALREADY_BOOKED", await (await hr.PostAsJsonAsync("/api/admin/rollover", request)).ErrorCodeAsync());
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await factory.ClientFor(employee).PostAsJsonAsync("/api/admin/rollover/preview", request)).StatusCode);

        await factory.QueryAsync(async db =>
        {
            (await db.EmployeeProfiles.SingleAsync(p => p.UserId == conflict.Id)).TakenAhead.Clear();
            return await db.SaveChangesAsync();
        });
        (await hr.PostAsJsonAsync("/api/admin/rollover", request)).EnsureSuccessStatusCode();
        var profile = await factory.ProfileAsync(employee);
        Assert.Equal((15m, 5m), (profile.AnnualLeaveBalance, profile.CarriedOverDaysLeft));
    }

    private async Task<HttpResponseMessage> SetDaysAsync(User user, params string[] workingDays)
    {
        return await (await factory.HrAdminClientAsync()).PatchAsJsonAsync(
            $"/api/admin/users/{user.Id}/working-days", new { workingDays });
    }
}
