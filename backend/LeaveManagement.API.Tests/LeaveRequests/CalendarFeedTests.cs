using System.Net;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity.Domain;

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

    [Fact]
    public async Task Colleagues_only_see_that_somebody_is_away()
    {
        var manager = await factory.AddManagerAsync();
        var sick = await factory.AddEmployeeAsync(manager, firstName: "Sam");
        var day = TestData.NextMonday();
        await factory.ClientFor(sick).CreateLeaveAsync(day, leaveType: "Sick");
        var colleague = await factory.AddEmployeeAsync(manager);

        Assert.Equal("Away", await TypeAsync(colleague));
        Assert.Equal("Sick", await TypeAsync(sick));
        Assert.Equal("Sick", await TypeAsync(manager));
        var path = (await (await factory.ClientFor(colleague).GetAsync("/api/team/calendar/feed-token")).DataAsync())
            .GetProperty("feedPath").GetString()!;
        Assert.Contains("SUMMARY:Sam Employee - Away [Pending]", await factory.CreateClient().GetStringAsync(path));
        Assert.Contains("SUMMARY:Sam Employee - ลา [รออนุมัติ]", await factory.CreateClient().GetStringAsync(path + "&lang=th"));

        async Task<string?> TypeAsync(User user)
        {
            var calendar = await factory.ClientFor(user).GetAsync($"/api/team/calendar?from={day:yyyy-MM-dd}&to={day:yyyy-MM-dd}");
            return (await calendar.DataAsync()).GetProperty("entries")[0].GetProperty("leaveType").GetString();
        }
    }
}
