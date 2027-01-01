using System.Net;
using System.Net.Http.Json;
using LeaveManagement.API.Data;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Leave;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.API.Tests.Admin;

public sealed class DepartmentTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>, IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task The_first_department_takes_over_the_names_that_people_have()
    {
        var admin = await factory.HrAdminClientAsync();
        var manager = await factory.AddManagerAsync();
        var employee = await factory.AddEmployeeAsync(manager);
        await SetDepartmentAsync(employee.Id, "people  team");

        (await AddAsync(admin, " Engineering ")).EnsureSuccessStatusCode();

        Assert.Equal(["Engineering", "people team"], await NamesAsync(admin));
        Assert.Equal("people team", (await factory.ProfileAsync(employee)).Department);
        Assert.Equal("DUPLICATE_DEPARTMENT", await (await AddAsync(admin, "ENGINEERING")).ErrorCodeAsync());
        Assert.Equal("INVALID_DEPARTMENT", await (await AddAsync(admin, "  ")).ErrorCodeAsync());
    }

    [Fact]
    public async Task A_new_name_is_for_everybody_and_a_used_department_stays()
    {
        var admin = await factory.HrAdminClientAsync();
        var manager = await factory.AddManagerAsync();
        (await AddAsync(admin, "Empty")).EnsureSuccessStatusCode();
        var ids = (await (await admin.GetAsync("/api/departments")).DataAsync()).EnumerateArray()
            .ToDictionary(row => row.GetProperty("name").GetString()!, row => row.GetProperty("id").GetGuid());

        (await admin.PutAsJsonAsync($"/api/departments/{ids["Engineering"]}", new { name = "Technology" })).EnsureSuccessStatusCode();

        Assert.Equal("Technology", (await factory.ProfileAsync(manager)).Department);
        Assert.Equal("Technology", (await factory.QueryAsync(db => db.ManagerProfiles.SingleAsync())).Department);
        Assert.Equal("DEPARTMENT_IN_USE", await (await admin.DeleteAsync($"/api/departments/{ids["Engineering"]}")).ErrorCodeAsync());
        (await admin.DeleteAsync($"/api/departments/{ids["Empty"]}")).EnsureSuccessStatusCode();
        Assert.Equal(["Technology"], await NamesAsync(admin));
        Assert.Equal(HttpStatusCode.Forbidden, (await factory.ClientFor(manager).GetAsync("/api/departments")).StatusCode);
    }

    [Fact]
    public async Task Who_registers_chooses_from_the_list()
    {
        var admin = await factory.HrAdminClientAsync();
        (await AddAsync(admin, "Sales")).EnsureSuccessStatusCode();
        var client = factory.CreateClient();
        var code = await factory.AddInvitationAsync();

        var invitation = await (await client.PostAsJsonAsync("/api/auth/invitation", new { registerKey = code })).DataAsync();
        Assert.Equal("Employee", invitation.GetProperty("role").GetString());
        Assert.Equal("Sales", Assert.Single(invitation.GetProperty("departments").EnumerateArray()).GetString());
        var wrong = await client.PostAsJsonAsync("/api/auth/invitation", new { registerKey = "INV-wrong" });
        Assert.Equal("INVALID_INVITATION", await wrong.ErrorCodeAsync());

        Assert.Equal(HttpStatusCode.BadRequest, (await RegisterAsync("Marketing")).StatusCode);
        (await RegisterAsync("sales")).EnsureSuccessStatusCode();
        Assert.Equal("Sales", (await factory.QueryAsync(db => db.EmployeeProfiles.SingleAsync())).Department);

        Task<HttpResponseMessage> RegisterAsync(string department)
        {
            return client.PostAsJsonAsync("/api/auth/register", new
            {
                username = "list.user",
                password = "Blue-Kettle-42",
                registerKey = code,
                role = "Employee",
                firstName = "List",
                lastName = "User",
                department
            });
        }
    }

    private Task<int> SetDepartmentAsync(Guid userId, string name)
    {
        return factory.QueryAsync(db => db.EmployeeProfiles.Where(profile => profile.UserId == userId)
            .ExecuteUpdateAsync(set => set.SetProperty(profile => profile.Department, name)));
    }

    private static Task<HttpResponseMessage> AddAsync(HttpClient admin, string name)
    {
        return admin.PostAsJsonAsync("/api/departments", new { name });
    }

    private static async Task<IEnumerable<string?>> NamesAsync(HttpClient admin)
    {
        return (await (await admin.GetAsync("/api/departments")).DataAsync()).EnumerateArray()
            .Select(row => row.GetProperty("name").GetString());
    }
}
