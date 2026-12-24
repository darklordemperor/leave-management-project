using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using LeaveManagement.API.Tests.Infrastructure;

namespace LeaveManagement.API.Tests.Admin;

public sealed class AdminEndpointTests : IClassFixture<LeaveApiFactory>
{
    private readonly LeaveApiFactory factory;

    public AdminEndpointTests(LeaveApiFactory factory)
    {
        this.factory = factory;
    }

    [Fact]
    public async Task Admin_can_list_users_and_view_leave_activity_timeline()
    {
        await factory.ResetDatabaseAsync();
        var anonymous = factory.CreateClient();

        await anonymous.PostAsJsonAsync("/api/auth/register", new
        {
            username = "manager.admin",
            password = "Manager@123",
            registerKey = "invite",
            role = "Manager",
            firstName = "Mina",
            lastName = "Manager",
            department = "Engineering"
        });

        await anonymous.PostAsJsonAsync("/api/auth/register", new
        {
            username = "employee.admin",
            password = "Employee@123",
            registerKey = "invite",
            role = "Employee",
            firstName = "Eli",
            lastName = "Employee",
            department = "Engineering",
            managerUsername = "manager.admin"
        });

        var employeeClient = await CreateAuthenticatedClientAsync("employee.admin", "Employee@123");
        var create = await employeeClient.PostAsJsonAsync("/api/leave-requests", new
        {
            leaveType = "Annual",
            startDate = "2026-07-01",
            endDate = "2026-07-02",
            reason = "Family appointment"
        });
        var createdJson = await JsonDocument.ParseAsync(await create.Content.ReadAsStreamAsync());
        var leaveRequestId = createdJson.RootElement.GetProperty("data").GetProperty("id").GetString();

        var managerClient = await CreateAuthenticatedClientAsync("manager.admin", "Manager@123");
        var approve = await managerClient.PatchAsync($"/api/leave-requests/{leaveRequestId}/approve", null);
        Assert.Equal(HttpStatusCode.OK, approve.StatusCode);

        var adminClient = await CreateAuthenticatedClientAsync("hradmin", "Admin@123");
        var users = await adminClient.GetAsync("/api/admin/users");
        var activity = await adminClient.GetAsync("/api/admin/activity-logs");

        Assert.Equal(HttpStatusCode.OK, users.StatusCode);
        Assert.Equal(HttpStatusCode.OK, activity.StatusCode);

        var usersJson = await JsonDocument.ParseAsync(await users.Content.ReadAsStreamAsync());
        var usernames = usersJson.RootElement
            .GetProperty("data")
            .EnumerateArray()
            .Select(user => user.GetProperty("username").GetString())
            .ToList();

        var employee = usersJson.RootElement.GetProperty("data").EnumerateArray()
            .Single(user => user.GetProperty("username").GetString() == "employee.admin");
        Assert.Equal("Eli", employee.GetProperty("firstName").GetString());
        Assert.Equal("Employee", employee.GetProperty("role").GetString());
        Assert.Equal("manager.admin", employee.GetProperty("managerUsername").GetString());
        Assert.Contains("manager.admin", usernames);
        Assert.Contains("employee.admin", usernames);

        var activityJson = await JsonDocument.ParseAsync(await activity.Content.ReadAsStreamAsync());
        var activities = activityJson.RootElement.GetProperty("data").GetProperty("items").EnumerateArray().ToList();

        Assert.Contains(activities, log => log.GetProperty("action").GetString() == "LeaveRequested"
                                           && log.GetProperty("actorUsername").GetString() == "employee.admin");
        Assert.Contains(activities, log => log.GetProperty("action").GetString() == "LeaveApproved"
                                           && log.GetProperty("actorUsername").GetString() == "manager.admin");
        Assert.All(activities, log => Assert.Equal(JsonValueKind.String, log.GetProperty("createdAt").ValueKind));
    }

    private async Task<HttpClient> CreateAuthenticatedClientAsync(string username, string password)
    {
        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new { username, password });
        login.EnsureSuccessStatusCode();
        var json = await JsonDocument.ParseAsync(await login.Content.ReadAsStreamAsync());
        var accessToken = json.RootElement.GetProperty("data").GetProperty("accessToken").GetString();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }
}
