using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity.Domain;

namespace LeaveManagement.API.Tests.LeaveRequests;

public sealed class TeamLeaveLimitTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>
{
    /// <summary>A Monday.</summary>
    private static readonly DateOnly Day = new(2027, 3, 1);

    [Fact]
    public async Task Simultaneous_requests_never_take_more_places_than_the_team_has()
    {
        var team = await NewTeamAsync(maxAwayPerDay: 2, size: 10);

        for (var round = 0; round < 10; round++)
        {
            // All contain the same Monday, but most periods are different, and some start on the weekend before
            var day = Day.AddDays(14 * round);
            var responses = await Task.WhenAll(team.Clients.Select((client, i) =>
                client.RequestLeaveAsync(day.AddDays(-(i % 3)), day.AddDays(i % 2), "Personal")));

            Assert.Equal(2, responses.Count(response => response.StatusCode == HttpStatusCode.Created));
            foreach (var refused in responses.Where(response => response.StatusCode != HttpStatusCode.Created))
            {
                Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
                Assert.Equal("TEAM_DAY_FULL", await refused.ErrorCodeAsync());
            }
        }
    }

    [Fact]
    public async Task Simultaneous_changes_never_take_more_places_than_the_team_has()
    {
        var team = await NewTeamAsync(maxAwayPerDay: 1, size: 6);
        var requests = new List<JsonElement>();
        for (var i = 0; i < team.Clients.Count; i++)
        {
            requests.Add(await (await team.Clients[i].RequestLeaveAsync(Day.AddDays(i))).DataAsync());
        }

        for (var round = 0; round < 15; round++)
        {
            var day = Day.AddDays(105 + 7 * round);
            var responses = await Task.WhenAll(team.Clients.Select((client, i) =>
                ChangeAsync(client, requests[i], day, day)));

            Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
            Assert.Equal(5, responses.Count(response => response.StatusCode == HttpStatusCode.Conflict));
            var winner = Array.FindIndex(responses, response => response.StatusCode == HttpStatusCode.OK);
            requests[winner] = await responses[winner].DataAsync();
        }
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("reject")]
    public async Task A_place_is_free_again_after(string decision)
    {
        var team = await NewTeamAsync(maxAwayPerDay: 1, size: 2);
        var id = await team.Clients[0].CreateLeaveAsync(Day);
        Assert.Equal(HttpStatusCode.Conflict, (await team.Clients[1].RequestLeaveAsync(Day)).StatusCode);

        var response = decision == "cancel"
            ? await team.Clients[0].PatchAsync($"/api/leave-requests/{id}/cancel", null)
            : await team.Manager.PatchAsJsonAsync(
                $"/api/leave-requests/{id}/reject", new { rejectionReason = "Not enough people left" });

        response.EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Created, (await team.Clients[1].RequestLeaveAsync(Day)).StatusCode);
    }

    [Fact]
    public async Task An_approved_request_keeps_its_place()
    {
        var team = await NewTeamAsync(maxAwayPerDay: 1, size: 2);
        var id = await team.Clients[0].CreateLeaveAsync(Day);
        (await team.Manager.PatchAsync($"/api/leave-requests/{id}/approve", null)).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Conflict, (await team.Clients[1].RequestLeaveAsync(Day)).StatusCode);
    }

    [Fact]
    public async Task Sick_leave_is_not_limited_and_takes_no_place()
    {
        var team = await NewTeamAsync(maxAwayPerDay: 1, size: 4);

        Assert.Equal(HttpStatusCode.Created, (await team.Clients[0].RequestLeaveAsync(Day, leaveType: "Sick")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await team.Clients[1].RequestLeaveAsync(Day)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await team.Clients[2].RequestLeaveAsync(Day, leaveType: "Sick")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await team.Clients[3].RequestLeaveAsync(Day)).StatusCode);
    }

    [Fact]
    public async Task Other_teams_and_employees_without_a_manager_do_not_count()
    {
        var team = await NewTeamAsync(maxAwayPerDay: 1, size: 1);
        var otherTeam = await NewTeamAsync(maxAwayPerDay: 1, size: 1);
        var alone = factory.ClientFor(await factory.AddEmployeeAsync());

        Assert.Equal(HttpStatusCode.Created, (await alone.RequestLeaveAsync(Day)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await otherTeam.Clients[0].RequestLeaveAsync(Day)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await team.Clients[0].RequestLeaveAsync(Day)).StatusCode);
    }

    [Fact]
    public async Task A_refused_request_names_the_day_and_costs_nothing()
    {
        var team = await NewTeamAsync(maxAwayPerDay: 1, size: 2);
        await team.Clients[0].CreateLeaveAsync(Day.AddDays(2));

        var response = await team.Clients[1].RequestLeaveAsync(Day, Day.AddDays(4));

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Too many people of your team are away on 2027-03-03", body.GetProperty("message").GetString());
        Assert.Equal(10, (await factory.ProfileAsync(team.Employees[1])).AnnualLeaveBalance);
    }

    [Fact]
    public async Task Weekends_are_never_full()
    {
        var team = await NewTeamAsync(maxAwayPerDay: 1, size: 2);
        var (friday, saturday, sunday) = (Day.AddDays(4), Day.AddDays(5), Day.AddDays(6));
        await team.Clients[0].CreateLeaveAsync(friday, sunday);

        const string url = "/api/leave-availability?from=2027-03-01&to=2027-03-14";
        var fullDays = (await (await team.Clients[1].GetAsync(url)).DataAsync()).GetProperty("fullDays");
        var response = await team.Clients[1].RequestLeaveAsync(saturday, Day.AddDays(7));

        Assert.Equal(["2027-03-05"], fullDays.EnumerateArray().Select(day => day.GetString()));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Theory]
    [InlineData(5, 8, 5, 8)] // Both from Saturday
    [InlineData(5, 7, 4, 9)] // Only the other one starts on the weekend
    [InlineData(2, 7, 6, 8)] // Only the new one starts on the weekend
    public async Task Leave_that_starts_on_a_weekend_takes_a_place_on_Monday(int otherStart, int otherEnd, int start, int end)
    {
        var team = await NewTeamAsync(maxAwayPerDay: 1, size: 2);
        await team.Clients[0].CreateLeaveAsync(Day.AddDays(otherStart), Day.AddDays(otherEnd));

        var response = await team.Clients[1].RequestLeaveAsync(Day.AddDays(start), Day.AddDays(end));

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Too many people of your team are away on 2027-03-08", body.GetProperty("message").GetString());
    }

    [Fact]
    public async Task The_own_place_does_not_block_a_change()
    {
        var team = await NewTeamAsync(maxAwayPerDay: 1, size: 1);
        var request = await (await team.Clients[0].RequestLeaveAsync(Day, Day.AddDays(2))).DataAsync();

        var response = await ChangeAsync(team.Clients[0], request, Day.AddDays(1), Day.AddDays(3));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task A_new_limit_only_affects_new_requests()
    {
        var team = await NewTeamAsync(maxAwayPerDay: null, size: 4);
        await team.Clients[0].CreateLeaveAsync(Day);
        await team.Clients[1].CreateLeaveAsync(Day);

        (await SetLimitAsync(team.Manager, 1)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await team.Clients[2].RequestLeaveAsync(Day)).StatusCode);

        (await SetLimitAsync(team.Manager, null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Created, (await team.Clients[2].RequestLeaveAsync(Day)).StatusCode);
    }

    [Fact]
    public async Task Only_managers_set_the_limit()
    {
        var team = await NewTeamAsync(maxAwayPerDay: 3, size: 1);

        Assert.Equal(HttpStatusCode.Forbidden, (await SetLimitAsync(team.Clients[0], 1)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await team.Clients[0].GetAsync("/api/team/leave-limit")).StatusCode);
        Assert.Equal("INVALID_LIMIT", await (await SetLimitAsync(team.Manager, 0)).ErrorCodeAsync());
        Assert.Equal(3, (await (await team.Manager.GetAsync("/api/team/leave-limit")).DataAsync())
            .GetProperty("maxAwayPerDay").GetInt32());
    }

    [Fact]
    public async Task Employees_see_their_days_left_and_the_full_days()
    {
        var team = await NewTeamAsync(maxAwayPerDay: 2, size: 3);
        await team.Clients[0].CreateLeaveAsync(Day, Day.AddDays(3));
        await team.Clients[1].CreateLeaveAsync(Day.AddDays(2), Day.AddDays(5));

        const string url = "/api/leave-availability?from=2027-03-01&to=2028-02-29";
        var own = await (await team.Clients[0].GetAsync(url)).DataAsync();
        var other = await (await team.Clients[2].GetAsync(url)).DataAsync();

        Assert.Equal(6m, own.GetProperty("annualDaysLeft").GetDecimal());
        Assert.Equal(5m, own.GetProperty("sickDaysLeft").GetDecimal());
        Assert.Equal(2, own.GetProperty("maxAwayPerDay").GetInt32());
        // Their own leave does not take a place away from them
        Assert.Empty(own.GetProperty("fullDays").EnumerateArray());
        Assert.Equal(["2027-03-03", "2027-03-04"], other.GetProperty("fullDays").EnumerateArray().Select(day => day.GetString()));
    }

    [Theory]
    [InlineData("from=2027-03-02&to=2027-03-01")]
    [InlineData("from=2027-03-01&to=2028-03-01")]
    public async Task The_period_of_the_availability_is_checked(string query)
    {
        var team = await NewTeamAsync(maxAwayPerDay: 2, size: 1);

        var response = await team.Clients[0].GetAsync($"/api/leave-availability?{query}");

        Assert.Equal("INVALID_DATE_RANGE", await response.ErrorCodeAsync());
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.HrAdminClientAsync()).GetAsync($"/api/leave-availability?{query}")).StatusCode);
    }

    private static Task<HttpResponseMessage> SetLimitAsync(HttpClient client, int? maxAwayPerDay)
    {
        return client.PutAsJsonAsync("/api/team/leave-limit", new { maxAwayPerDay });
    }

    private static Task<HttpResponseMessage> ChangeAsync(HttpClient client, JsonElement request, DateOnly start, DateOnly end)
    {
        return client.PutAsJsonAsync($"/api/leave-requests/{request.GetProperty("id").GetGuid()}", new
        {
            leaveType = "Annual",
            startDate = start,
            endDate = end,
            reason = "Changed",
            version = request.GetProperty("version").GetUInt32()
        });
    }

    private async Task<Team> NewTeamAsync(int? maxAwayPerDay, int size)
    {
        var manager = await factory.AddManagerAsync(maxAwayPerDay);
        var employees = new List<User>();
        for (var i = 0; i < size; i++)
        {
            employees.Add(await factory.AddEmployeeAsync(manager));
        }

        return new Team(factory.ClientFor(manager), employees, [.. employees.Select(factory.ClientFor)]);
    }

    private sealed record Team(HttpClient Manager, IReadOnlyList<User> Employees, IReadOnlyList<HttpClient> Clients);
}
