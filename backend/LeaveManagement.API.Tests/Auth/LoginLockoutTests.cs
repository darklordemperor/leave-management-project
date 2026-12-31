using System.Net;
using System.Net.Http.Json;
using LeaveManagement.API.Tests.Infrastructure;

namespace LeaveManagement.API.Tests.Auth;

public sealed class LoginLockoutTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>
{
    [Fact]
    public async Task Five_wrong_passwords_lock_the_account_and_show_in_the_history()
    {
        var client = factory.CreateClient();
        (await client.PostAsJsonAsync("/api/auth/register", new
        {
            username = "lockout.user",
            password = "CorrectPassword@123",
            registerKey = await factory.AddInvitationAsync(),
            role = "Employee",
            firstName = "Lock",
            lastName = "Test",
            department = "Sec"
        })).EnsureSuccessStatusCode();

        HttpResponseMessage last = null!;
        for (var i = 0; i < 5; i++)
        {
            last = await client.PostAsJsonAsync("/api/auth/login", new { username = "lockout.user", password = "WrongPassword@999" });
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, last.StatusCode);
        Assert.Equal("ACCOUNT_LOCKED", await last.ErrorCodeAsync());

        var history = await (await (await factory.HrAdminClientAsync()).GetAsync("/api/admin/login-history")).DataAsync();
        Assert.Contains(history.GetProperty("items").EnumerateArray(), attempt =>
            attempt.GetProperty("username").GetString() == "lockout.user"
            && attempt.GetProperty("failureReason").GetString() == "AccountLocked");
    }
}
