using System.Net;
using System.Net.Http.Json;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Leave;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.API.Tests.LeaveRequests;

public sealed class WorkingDaysTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>
{
    private static readonly DateOnly Friday = new(2027, 3, 5);

    [Theory]
    [InlineData("2027-03-05", "2027-03-05", 1)] // Friday
    [InlineData("2027-03-05", "2027-03-08", 2)] // Friday to Monday
    [InlineData("2027-03-06", "2027-03-07", 0)] // Saturday and Sunday
    [InlineData("2027-03-07", "2027-03-13", 5)] // Sunday to Saturday
    [InlineData("2027-03-01", "2027-03-31", 23)]
    public void Only_Monday_to_Friday_count(string start, string end, int expected)
    {
        Assert.Equal(expected, LeaveRequest.CountWorkingDays(DateOnly.Parse(start), DateOnly.Parse(end)));
    }

    [Fact]
    public void Every_period_has_the_same_days_as_counting_them_one_by_one()
    {
        for (var start = Friday; start < Friday.AddDays(7); start = start.AddDays(1))
        {
            var expected = 0;
            for (var end = start; end < start.AddDays(30); end = end.AddDays(1))
            {
                expected += end.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? 0 : 1;
                Assert.Equal(expected, LeaveRequest.CountWorkingDays(start, end));
            }
        }

        Assert.Equal(2_608_615, LeaveRequest.CountWorkingDays(DateOnly.MinValue, DateOnly.MaxValue));
    }

    [Fact]
    public async Task A_weekend_costs_nothing_and_comes_back_as_nothing()
    {
        var employee = await factory.AddEmployeeAsync(annual: 2);
        var client = factory.ClientFor(employee);

        // Four days in the calendar, with a balance of two
        var created = await (await client.RequestLeaveAsync(Friday, Friday.AddDays(3))).DataAsync();
        Assert.Equal(2, created.GetProperty("days").GetInt32());
        Assert.Equal(0, (await factory.ProfileAsync(employee)).AnnualLeaveBalance);

        (await client.PatchAsync($"/api/leave-requests/{created.GetProperty("id").GetGuid()}/cancel", null))
            .EnsureSuccessStatusCode();
        Assert.Equal(2, (await factory.ProfileAsync(employee)).AnnualLeaveBalance);
    }

    [Theory]
    [InlineData("cancel", 10)]
    [InlineData("reject", 10)]
    [InlineData("change", 8)]
    public async Task A_request_that_paid_for_its_weekend_gets_all_of_it_back(string action, int expected)
    {
        var manager = await factory.AddManagerAsync();
        var employee = await factory.AddEmployeeAsync(manager, annual: 6);
        var client = factory.ClientFor(employee);
        var id = Guid.NewGuid();
        // From before weekends were free: 4 of 10 days for Friday to Monday
        await factory.QueryAsync(db =>
        {
            db.LeaveRequests.Add(new LeaveRequest
            {
                Id = id,
                EmployeeId = employee.Id,
                LeaveType = LeaveType.Annual,
                StartDate = Friday,
                EndDate = Friday.AddDays(3),
                Days = 4,
                Reason = "Old request",
                IdempotencyKey = Guid.NewGuid().ToString(),
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow,
                ExpiresAt = DateTime.UtcNow.AddDays(30)
            });
            return db.SaveChangesAsync();
        });

        var response = action switch
        {
            "cancel" => await client.PatchAsync($"/api/leave-requests/{id}/cancel", null),
            "reject" => await factory.ClientFor(manager).PatchAsJsonAsync(
                $"/api/leave-requests/{id}/reject", new { rejectionReason = "Not enough people left" }),
            _ => await client.PutAsJsonAsync($"/api/leave-requests/{id}", new
            {
                leaveType = "Annual",
                startDate = Friday,
                endDate = Friday.AddDays(3),
                reason = "Only the reason is new",
                version = await factory.QueryAsync(db =>
                    db.LeaveRequests.Where(request => request.Id == id).Select(request => request.Version).SingleAsync())
            })
        };

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(expected, (await factory.ProfileAsync(employee)).AnnualLeaveBalance);
    }
}
