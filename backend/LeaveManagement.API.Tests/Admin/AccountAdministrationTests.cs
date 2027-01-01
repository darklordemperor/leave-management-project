using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Identity.Domain;
using LeaveManagement.Leave;
using LeaveManagement.Leave.Domain;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.API.Tests.Admin;

/// <summary>Several HR admins, other roles, and invitations from a file.</summary>
public sealed class AccountAdministrationTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>
{
    [Fact]
    public async Task Of_two_hr_admins_who_deactivate_each_other_one_stays()
    {
        var hr = await factory.HrAdminClientAsync();
        var invitation = await (await hr.PostAsJsonAsync("/api/admin/invitations", new { role = "HRAdmin", name = " Second " })).DataAsync();
        Assert.Equal("Second", invitation.GetProperty("name").GetString());
        var username = $"hr.{Guid.NewGuid():N}";
        (await factory.CreateClient().PostAsJsonAsync("/api/auth/register", new
        {
            username,
            password = "Blue-Kettle-42",
            registerKey = invitation.GetProperty("code").GetString(),
            role = "HRAdmin",
            firstName = "Second",
            lastName = "Admin",
            department = "HR"
        })).EnsureSuccessStatusCode();
        var second = await factory.QueryAsync(db => db.Users.SingleAsync(u => u.Username == username));
        Assert.Equal(UserRole.HRAdmin, second.Role);
        Assert.False(await factory.QueryAsync(db => db.EmployeeProfiles.AnyAsync(p => p.UserId == second.Id)));

        var answers = await Task.WhenAll(
            SetActiveAsync(hr, second.Id, false), SetActiveAsync(factory.ClientFor(second), IdentityModel.SeedHrAdminId, false));

        // The loser is refused, either as the last one or because the account is deactivated by then
        Assert.Single(answers, answer => answer.StatusCode == HttpStatusCode.OK);
        var left = Assert.Single(await factory.QueryAsync(db =>
            db.Users.Where(u => u.Role == UserRole.HRAdmin && u.IsActive).ToListAsync()));

        // Back to how it was for the other tests
        foreach (var id in new[] { IdentityModel.SeedHrAdminId, second.Id }.Where(id => id != left.Id))
        {
            (await SetActiveAsync(factory.ClientFor(left), id, true)).EnsureSuccessStatusCode();
        }
    }

    [Fact]
    public async Task An_employee_becomes_a_manager_at_once_and_keeps_the_leave()
    {
        var oldManager = await factory.AddManagerAsync();
        var employee = await factory.AddEmployeeAsync(oldManager);
        var client = factory.ClientFor(employee);
        var id = await client.CreateLeaveAsync(TestData.NextMonday());

        (await ChangeRoleAsync(employee, new { role = "Manager" })).EnsureSuccessStatusCode();

        // The old token says Employee
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/leave-requests")).StatusCode);
        employee.Role = UserRole.Manager;
        var asManager = factory.ClientFor(employee);
        Assert.Equal(HttpStatusCode.OK, (await asManager.GetAsync("/api/team/leave-limit")).StatusCode);
        var profile = await factory.ProfileAsync(employee);
        Assert.Null(profile.ManagerId);
        Assert.Equal(9, profile.AnnualLeaveBalance);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await factory.ClientFor(oldManager).PatchAsync($"/api/leave-requests/{id}/approve", null)).StatusCode);
        Assert.Equal(
            HttpStatusCode.OK,
            (await (await factory.HrAdminClientAsync()).PatchAsync($"/api/leave-requests/{id}/approve", null)).StatusCode);

        // A new employee can get them as manager
        var hr = await factory.HrAdminClientAsync();
        var member = await factory.AddEmployeeAsync();
        (await hr.PatchAsJsonAsync($"/api/admin/users/{member.Id}/manager", new { managerUsername = employee.Username }))
            .EnsureSuccessStatusCode();
        Assert.Equal(employee.Id, (await factory.ProfileAsync(member)).ManagerId);
    }

    [Fact]
    public async Task A_manager_who_becomes_an_employee_gives_the_team_away()
    {
        var manager = await factory.AddManagerAsync(maxAwayPerDay: 1);
        var other = await factory.AddManagerAsync();
        var member = await factory.AddEmployeeAsync(manager);

        foreach (var request in new object[]
                 {
                     new { role = "Employee" },
                     new { role = "Employee", replacementManagerUsername = manager.Username },
                     new { role = "Employee", replacementManagerUsername = other.Username, managerUsername = "nobody" },
                     new { role = "HRAdmin" },
                     new { role = "2" + "2" }
                 })
        {
            Assert.Equal("ROLE_CHANGE_FAILED", await (await ChangeRoleAsync(manager, request)).ErrorCodeAsync());
        }

        Assert.Equal(manager.Id, (await factory.ProfileAsync(member)).ManagerId);

        (await ChangeRoleAsync(
            manager,
            new { role = "Employee", replacementManagerUsername = other.Username, managerUsername = other.Username }))
            .EnsureSuccessStatusCode();

        Assert.Equal(other.Id, (await factory.ProfileAsync(member)).ManagerId);
        Assert.Equal(other.Id, (await factory.ProfileAsync(manager)).ManagerId);
        Assert.False(await factory.QueryAsync(db => db.ManagerProfiles.AnyAsync(p => p.UserId == manager.Id)));
        Assert.Equal(1, await factory.QueryAsync(db => db.ActivityLogs.CountAsync(log =>
            log.Action == ActivityAction.UserRoleChanged && log.Message.EndsWith("an employee."))));
    }

    [Fact]
    public async Task The_role_of_an_hr_admin_or_somebody_who_is_gone_stays()
    {
        var gone = await factory.AddEmployeeAsync();
        var hr = await factory.HrAdminClientAsync();
        (await SetActiveAsync(hr, gone.Id, false)).EnsureSuccessStatusCode();
        var admin = await factory.QueryAsync(db => db.Users.SingleAsync(u => u.Id == IdentityModel.SeedHrAdminId));

        Assert.Equal(HttpStatusCode.BadRequest, (await ChangeRoleAsync(admin, new { role = "Manager" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ChangeRoleAsync(gone, new { role = "Manager" })).StatusCode);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await hr.PatchAsJsonAsync($"/api/admin/users/{Guid.NewGuid()}/role", new { role = "Manager" })).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await factory.ClientFor(await factory.AddManagerAsync())
                .PatchAsJsonAsync($"/api/admin/users/{gone.Id}/role", new { role = "Manager" })).StatusCode);
    }

    [Fact]
    public async Task A_file_invites_everybody_or_nobody()
    {
        var manager = await factory.AddManagerAsync();
        var hr = await factory.HrAdminClientAsync();
        var bad = $"""
            name,role,manager
            "Doe, Jane",employee,{manager.Username}

            ,Employee,
            Bob,Boss,
            Eve,HRAdmin,
            Max,Manager,{manager.Username}
            Ann,Employee,nobody
            """;

        var rows = (await (await ImportAsync(hr, bad)).DataAsync()).GetProperty("rows").EnumerateArray().ToList();
        Assert.Equal([2, 4, 5, 6, 7, 8], rows.Select(row => row.GetProperty("line").GetInt32()));
        Assert.Equal("Doe, Jane", rows[0].GetProperty("name").GetString());
        Assert.Equal(
            [false, true, true, true, true, true],
            rows.Select(row => row.GetProperty("error").ValueKind != JsonValueKind.Null));

        var good = $"Jane;Employee;{manager.Username}\r\nสมชาย;manager;";
        Assert.Empty((await (await ImportAsync(hr, good, "&checkOnly=true")).DataAsync()).GetProperty("created").EnumerateArray());
        Assert.False(await factory.QueryAsync(db => db.Invitations.AnyAsync(i => i.Name != null && i.Name != "Second")));

        var created = (await (await ImportAsync(hr, good)).DataAsync()).GetProperty("created").EnumerateArray().ToList();
        Assert.Equal(["Jane", "สมชาย"], created.Select(row => row.GetProperty("name").GetString()));
        var saved = await factory.QueryAsync(db => db.Invitations.SingleAsync(i => i.Name == "Jane"));
        Assert.Equal((manager.Id, UserRole.Employee), (saved.ManagerId, saved.Role));
        Assert.Equal(created[0].GetProperty("code").GetString(), saved.Code);
    }

    [Theory]
    [InlineData("people.txt", "Jane,Employee,")]
    [InlineData("people.csv", "name,role,manager")]
    [InlineData("people.csv", "")]
    public async Task A_file_without_people_is_refused(string fileName, string content)
    {
        var response = await ImportAsync(await factory.HrAdminClientAsync(), content, fileName: fileName);

        Assert.Equal("INVALID_INVITATION_FILE", await response.ErrorCodeAsync());
    }

    [Fact]
    public async Task Only_hr_imports_and_only_so_many()
    {
        var tooMany = string.Join('\n', Enumerable.Range(0, InvitationFile.MaxRows + 1).Select(i => $"Person {i},Employee,"));

        Assert.Equal(
            "INVALID_INVITATION_FILE", await (await ImportAsync(await factory.HrAdminClientAsync(), tooMany)).ErrorCodeAsync());
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await ImportAsync(factory.ClientFor(await factory.AddManagerAsync()), "Jane,Employee,")).StatusCode);
    }

    private static async Task<HttpResponseMessage> ImportAsync(
        HttpClient client, string content, string query = "", string fileName = "people.csv")
    {
        using var file = new ByteArrayContent(Encoding.UTF8.GetBytes(content));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        using var form = new MultipartFormDataContent { { file, "file", fileName } };
        return await client.PostAsync($"/api/admin/invitations/import?expiresInDays=14{query}", form);
    }

    private async Task<HttpResponseMessage> ChangeRoleAsync(User user, object request)
    {
        return await (await factory.HrAdminClientAsync()).PatchAsJsonAsync($"/api/admin/users/{user.Id}/role", request);
    }

    private static Task<HttpResponseMessage> SetActiveAsync(HttpClient client, Guid userId, bool isActive)
    {
        return client.PatchAsJsonAsync($"/api/admin/users/{userId}/status", new { isActive });
    }
}
