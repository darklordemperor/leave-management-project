using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity.Contracts;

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
        var managerInvite = await factory.AddInvitationAsync(UserRole.Manager);
        var employeeInvite = await factory.AddInvitationAsync(UserRole.Employee);

        var regMgr = await anonymous.PostAsJsonAsync("/api/auth/register", new
        {
            username = "manager.admin",
            password = "Blue-Kettle-42",
            registerKey = managerInvite,
            role = "Manager",
            firstName = "Mina",
            lastName = "Manager",
            department = "Engineering"
        });
        Assert.Equal(HttpStatusCode.OK, regMgr.StatusCode);

        var regEmp = await anonymous.PostAsJsonAsync("/api/auth/register", new
        {
            username = "employee.admin",
            password = "Blue-Kettle-42",
            registerKey = employeeInvite,
            role = "Employee",
            firstName = "Eli",
            lastName = "Employee",
            department = "Engineering",
            managerUsername = "manager.admin"
        });
        Assert.Equal(HttpStatusCode.OK, regEmp.StatusCode);

        var employeeClient = await CreateAuthenticatedClientAsync("employee.admin", "Blue-Kettle-42");
        var create = await employeeClient.PostAsJsonAsync("/api/leave-requests", new
        {
            leaveType = "Annual",
            startDate = "2026-07-01",
            endDate = "2026-07-02",
            reason = "Family appointment"
        });
        var createdJson = await JsonDocument.ParseAsync(await create.Content.ReadAsStreamAsync());
        var leaveRequestId = createdJson.RootElement.GetProperty("data").GetProperty("id").GetString();

        var managerClient = await CreateAuthenticatedClientAsync("manager.admin", "Blue-Kettle-42");
        var approve = await managerClient.PatchAsync($"/api/leave-requests/{leaveRequestId}/approve", null);
        Assert.Equal(HttpStatusCode.OK, approve.StatusCode);

        // Also submit and cancel a request to verify LeaveCancelled is logged
        var createCancel = await employeeClient.PostAsJsonAsync("/api/leave-requests", new
        {
            leaveType = "Annual",
            startDate = "2026-07-06",
            endDate = "2026-07-06",
            reason = "Errand"
        });
        var cancelId = (await createCancel.DataAsync()).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await employeeClient.PatchAsync($"/api/leave-requests/{cancelId}/cancel", null)).StatusCode);

        var adminClient = await CreateAuthenticatedClientAsync("hradmin", "Admin@123");
        var users = await adminClient.GetAsync("/api/admin/users");
        var activity = await adminClient.GetAsync("/api/admin/activity-logs");

        Assert.Equal(HttpStatusCode.OK, users.StatusCode);
        Assert.Equal(HttpStatusCode.OK, activity.StatusCode);

        var usersJson = await JsonDocument.ParseAsync(await users.Content.ReadAsStreamAsync());
        var userItems = usersJson.RootElement
            .GetProperty("data")
            .GetProperty("items")
            .EnumerateArray()
            .ToList();
        var usernames = userItems
            .Select(user => user.GetProperty("username").GetString())
            .ToList();

        var employee = userItems.Single(user => user.GetProperty("username").GetString() == "employee.admin");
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
        Assert.Contains(activities, log => log.GetProperty("action").GetString() == "LeaveCancelled"
                                           && log.GetProperty("actorUsername").GetString() == "employee.admin");
        Assert.All(activities, log => Assert.Equal(JsonValueKind.String, log.GetProperty("createdAt").ValueKind));
    }

    [Fact]
    public async Task Admin_can_manage_invitations_reassign_manager_and_adjust_balances()
    {
        await factory.ResetDatabaseAsync();
        var adminClient = await factory.HrAdminClientAsync();
        var manager1 = await factory.AddManagerAsync();
        var manager2 = await factory.AddManagerAsync();
        var employee = await factory.AddEmployeeAsync(manager1, annual: 10, sick: 5);

        // Create, list, and delete an invitation
        var createInvite = await adminClient.PostAsJsonAsync("/api/admin/invitations", new
        {
            role = "Employee",
            managerUsername = manager1.Username,
            expiresInDays = 14
        });
        Assert.Equal(HttpStatusCode.OK, createInvite.StatusCode);
        var inviteData = await createInvite.DataAsync();
        var inviteId = inviteData.GetProperty("id").GetGuid();
        Assert.Equal(manager1.Username, inviteData.GetProperty("managerUsername").GetString());

        var listInvites = await adminClient.GetAsync("/api/admin/invitations");
        Assert.Equal(HttpStatusCode.OK, listInvites.StatusCode);
        var inviteItems = (await listInvites.DataAsync()).GetProperty("items").EnumerateArray().ToList();
        Assert.Single(inviteItems);

        Assert.Equal(HttpStatusCode.OK, (await adminClient.DeleteAsync($"/api/admin/invitations/{inviteId}")).StatusCode);

        // Reassign employee manager
        var reassign = await adminClient.PatchAsJsonAsync($"/api/admin/users/{employee.Id}/manager", new
        {
            managerUsername = manager2.Username
        });
        Assert.Equal(HttpStatusCode.OK, reassign.StatusCode);
        Assert.Equal(manager2.Id, (await factory.ProfileAsync(employee)).ManagerId);

        // Adjust employee balances
        var balance = await adminClient.PatchAsJsonAsync($"/api/admin/users/{employee.Id}/balance", new
        {
            annualLeaveBalance = 18,
            sickLeaveBalance = 9
        });
        Assert.Equal(HttpStatusCode.OK, balance.StatusCode);
        var updatedProfile = await factory.ProfileAsync(employee);
        Assert.Equal(18, updatedProfile.AnnualLeaveBalance);
        Assert.Equal(9, updatedProfile.SickLeaveBalance);

        // Verify activity logs contain both admin actions
        var activity = await adminClient.GetAsync("/api/admin/activity-logs");
        var logs = (await activity.DataAsync()).GetProperty("items").EnumerateArray().ToList();
        Assert.Contains(logs, l => l.GetProperty("action").GetString() == "EmployeeManagerChanged");
        Assert.Contains(logs, l => l.GetProperty("action").GetString() == "EmployeeBalanceAdjusted");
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
