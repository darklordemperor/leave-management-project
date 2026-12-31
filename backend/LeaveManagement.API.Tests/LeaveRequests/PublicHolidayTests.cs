using System.Net;
using System.Net.Http.Json;
using LeaveManagement.API.Tests.Infrastructure;

namespace LeaveManagement.API.Tests.LeaveRequests;

public sealed class PublicHolidayTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>
{
    [Fact]
    public async Task Public_holidays_are_excluded_from_leave_days_and_team_limits()
    {
        await factory.ResetDatabaseAsync();
        var admin = await factory.HrAdminClientAsync();
        var manager = await factory.AddManagerAsync(maxAwayPerDay: 1);
        var employee1 = await factory.AddEmployeeAsync(manager, annual: 10);
        var employee2 = await factory.AddEmployeeAsync(manager, annual: 10);

        // 2027-04-14 is a Wednesday
        var holiday = new DateOnly(2027, 4, 14);
        var created = await admin.PostAsJsonAsync("/api/public-holidays", new
        {
            date = holiday,
            name = "Songkran"
        });
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var holidayId = (await created.DataAsync()).GetProperty("id").GetGuid();

        // Duplicate date returns 409
        var duplicate = await admin.PostAsJsonAsync("/api/public-holidays", new
        {
            date = holiday,
            name = "Duplicate"
        });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        // Mon 2027-04-12 to Fri 2027-04-16 is 5 weekdays minus 1 holiday = 4 days
        var client1 = factory.ClientFor(employee1);
        var leaveResponse = await client1.RequestLeaveAsync(new DateOnly(2027, 4, 12), new DateOnly(2027, 4, 16));
        Assert.Equal(HttpStatusCode.Created, leaveResponse.StatusCode);
        var leaveData = await leaveResponse.DataAsync();
        Assert.Equal(4, leaveData.GetProperty("days").GetInt32());
        Assert.Equal(6, (await factory.ProfileAsync(employee1)).AnnualLeaveBalance);

        // Employee 2 requests ONLY the holiday day: costs 0 days and is NOT blocked by team limit
        var client2 = factory.ClientFor(employee2);
        var availability = await client2.GetAsync("/api/leave-availability?from=2027-04-12&to=2027-04-16");
        var availData = await availability.DataAsync();
        var fullDays = availData.GetProperty("fullDays").EnumerateArray().Select(x => x.GetString()).ToList();
        var holidays = availData.GetProperty("holidays").EnumerateArray().Select(x => x.GetString()).ToList();
        Assert.Contains("2027-04-14", holidays);
        Assert.DoesNotContain("2027-04-14", fullDays);

        var onHoliday = await client2.RequestLeaveAsync(holiday, holiday);
        Assert.Equal(HttpStatusCode.Created, onHoliday.StatusCode);
        Assert.Equal(0, (await onHoliday.DataAsync()).GetProperty("days").GetInt32());

        // HRAdmin can delete holiday
        Assert.Equal(HttpStatusCode.OK, (await admin.DeleteAsync($"/api/public-holidays/{holidayId}")).StatusCode);
    }
}
