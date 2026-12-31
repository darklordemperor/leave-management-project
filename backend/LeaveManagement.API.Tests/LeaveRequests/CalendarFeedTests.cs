using System.Net;
using LeaveManagement.API.Tests.Infrastructure;

namespace LeaveManagement.API.Tests.LeaveRequests;

public sealed class CalendarFeedTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>
{
    [Fact]
    public async Task The_feed_shows_the_team_until_the_token_is_rotated()
    {
        var manager = await factory.AddManagerAsync();
        await factory.ClientFor(await factory.AddEmployeeAsync(manager)).CreateLeaveAsync(TestData.NextMonday());
        var client = factory.ClientFor(manager);
        var path = (await (await client.GetAsync("/api/team/calendar/feed-token")).DataAsync()).GetProperty("feedPath").GetString()!;

        var feed = await factory.CreateClient().GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, feed.StatusCode);
        var text = await feed.Content.ReadAsStringAsync();
        Assert.Contains("BEGIN:VCALENDAR", text);
        Assert.Contains("SUMMARY:Test Employee - Annual [Pending]", text);

        (await client.PostAsync("/api/team/calendar/feed-token/rotate", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync(path)).StatusCode);
    }
}
