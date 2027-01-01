using System.Net;
using System.Net.Http.Json;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Identity.Domain;
using LeaveManagement.Leave;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.API.Tests.Auth;

public sealed class DeactivatedUserTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>
{
    private const string Password = "Blue-Kettle-42";

    [Fact]
    public async Task An_access_token_stops_working_at_once_and_works_again_after_reactivation()
    {
        var employee = await factory.AddEmployeeAsync();
        var client = factory.ClientFor(employee);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/leave-requests")).StatusCode);

        await SetStatusAsync(employee, isActive: false);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/leave-requests")).StatusCode);

        await SetStatusAsync(employee, isActive: true);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/leave-requests")).StatusCode);
    }

    [Fact]
    public async Task The_notification_hub_refuses_the_token_from_the_query_too()
    {
        var employee = await factory.AddEmployeeAsync();
        var token = factory.ClientFor(employee).DefaultRequestHeaders.Authorization!.Parameter;
        var path = $"/hubs/notifications/negotiate?negotiateVersion=1&access_token={token}";
        var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await anonymous.PostAsync(path, null)).StatusCode);

        await SetStatusAsync(employee, isActive: false);

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync(path, null)).StatusCode);
    }

    [Fact]
    public async Task The_calendar_feed_stops_because_it_needs_no_sign_in()
    {
        var employee = await factory.AddEmployeeAsync();
        var response = await factory.ClientFor(employee).GetAsync("/api/team/calendar/feed-token");
        var path = (await response.DataAsync()).GetProperty("feedPath").GetString()!;
        var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync(path)).StatusCode);

        await SetStatusAsync(employee, isActive: false);

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(path)).StatusCode);
    }

    [Fact]
    public async Task Only_somebody_with_the_password_learns_that_an_account_is_deactivated()
    {
        var employee = await factory.AddEmployeeAsync();
        await factory.QueryAsync(db => db.Users
            .Where(user => user.Id == employee.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(user => user.PasswordHash, BCrypt.Net.BCrypt.HashPassword(Password))));
        await SetStatusAsync(employee, isActive: false);

        var wrong = await LoginAsync(employee.Username, "Wrong@1234");
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.NotEqual("ACCOUNT_DEACTIVATED", await wrong.ErrorCodeAsync());

        var right = await LoginAsync(employee.Username, Password);
        Assert.Equal(HttpStatusCode.Forbidden, right.StatusCode);
        Assert.Equal("ACCOUNT_DEACTIVATED", await right.ErrorCodeAsync());
    }

    [Fact]
    public async Task A_deactivated_manager_gets_no_new_employees()
    {
        var manager = await factory.AddManagerAsync();
        var invitation = await factory.AddInvitationAsync(UserRole.Employee, manager.Id);
        await SetStatusAsync(manager, isActive: false);

        // The invitation is older than the deactivation, so it still works, only without the manager
        var username = $"new.{Guid.NewGuid():N}";
        var registered = await factory.CreateClient().PostAsJsonAsync("/api/auth/register", new
        {
            username,
            password = Password,
            registerKey = invitation,
            role = "Employee",
            firstName = "New",
            lastName = "Employee",
            department = "Engineering"
        });
        registered.EnsureSuccessStatusCode();
        Assert.Null(await factory.QueryAsync(async db =>
        {
            var user = await db.Users.SingleAsync(u => u.Username == username);
            return (await db.EmployeeProfiles.SingleAsync(p => p.UserId == user.Id)).ManagerId;
        }));

        var hr = await factory.HrAdminClientAsync();
        var employee = await factory.AddEmployeeAsync();
        var assigned = await hr.PatchAsJsonAsync(
            $"/api/admin/users/{employee.Id}/manager", new { managerUsername = manager.Username });
        Assert.Equal(HttpStatusCode.BadRequest, assigned.StatusCode);
    }

    private Task<HttpResponseMessage> LoginAsync(string username, string password)
    {
        return factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { username, password });
    }

    private async Task SetStatusAsync(User user, bool isActive)
    {
        var hr = await factory.HrAdminClientAsync();
        (await hr.PatchAsJsonAsync($"/api/admin/users/{user.Id}/status", new { isActive })).EnsureSuccessStatusCode();
    }
}
