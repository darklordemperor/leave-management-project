using System.Net;
using System.Net.Http.Json;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Leave;
using LeaveManagement.Leave.Domain;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.API.Tests.LeaveRequests;

public sealed class ReasonLengthTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>
{
    private static readonly DateOnly Day = new(2027, 3, 1);
    private static readonly string Longest = new('x', 1000);

    [Fact]
    public async Task The_longest_rejection_reason_is_saved_and_logged_completely()
    {
        var (_, manager, url) = await NewRequestAsync();

        var response = await manager.PatchAsJsonAsync($"{url}/reject", new { rejectionReason = Longest });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var id = Guid.Parse(url.Split('/')[^1]);
        Assert.Equal(Longest, await factory.QueryAsync(db =>
            db.LeaveRequests.Where(request => request.Id == id).Select(request => request.RejectionReason).SingleAsync()));
        Assert.EndsWith(Longest, await factory.QueryAsync(db =>
            db.ActivityLogs.Where(log => log.LeaveRequestId == id && log.Action == ActivityAction.LeaveRejected)
                .Select(log => log.Message).SingleAsync()));
    }

    [Fact]
    public async Task A_rejection_reason_that_is_too_long_is_refused()
    {
        var (_, manager, url) = await NewRequestAsync();

        var response = await manager.PatchAsJsonAsync($"{url}/reject", new { rejectionReason = Longest + "x" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("INVALID_REJECTION_REASON", await response.ErrorCodeAsync());
    }

    [Theory]
    [InlineData(1000, HttpStatusCode.Created)]
    [InlineData(1001, HttpStatusCode.BadRequest)]
    [InlineData(null, HttpStatusCode.BadRequest)]
    public async Task The_reason_of_a_new_request_is_checked(int? length, HttpStatusCode expected)
    {
        var client = factory.ClientFor(await factory.AddEmployeeAsync());

        var response = await client.PostAsJsonAsync("/api/leave-requests", Body(length));

        Assert.Equal(expected, response.StatusCode);
        if (expected == HttpStatusCode.BadRequest)
        {
            Assert.Equal("INVALID_REASON", await response.ErrorCodeAsync());
        }
    }

    [Fact]
    public async Task The_reason_of_a_changed_request_is_checked()
    {
        var (employee, _, url) = await NewRequestAsync();

        var response = await employee.PutAsJsonAsync(url, Body(1001));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("INVALID_REASON", await response.ErrorCodeAsync());
    }

    private static object Body(int? length) => new
    {
        leaveType = "Annual",
        startDate = Day,
        endDate = Day,
        reason = length is { } count ? new string('x', count) : null,
        version = 1
    };

    private async Task<(HttpClient Employee, HttpClient Manager, string Url)> NewRequestAsync()
    {
        var manager = await factory.AddManagerAsync();
        var employee = factory.ClientFor(await factory.AddEmployeeAsync(manager));
        return (employee, factory.ClientFor(manager), $"/api/leave-requests/{await employee.CreateLeaveAsync(Day)}");
    }
}
