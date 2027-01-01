using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LeaveManagement.API.Data;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Identity.Domain;
using LeaveManagement.Leave;
using LeaveManagement.Leave.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LeaveManagement.API.Tests.Auth;

public sealed class AuthEndpointTests : IClassFixture<LeaveApiFactory>
{
    private readonly LeaveApiFactory factory;

    public AuthEndpointTests(LeaveApiFactory factory)
    {
        this.factory = factory;
    }

    [Fact]
    public async Task Register_creates_employee_profile_and_returns_access_and_refresh_tokens()
    {
        await factory.ResetDatabaseAsync();
        var inviteCode = await factory.AddInvitationAsync(UserRole.Employee);
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/register", new
        {
            username = "employee.auth",
            password = "Blue-Kettle-42",
            registerKey = inviteCode,
            role = "Employee",
            firstName = "Ada",
            lastName = "Lovelace",
            department = "Engineering"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var auth = await ReadAuthResponseAsync(response);
        Assert.False(string.IsNullOrWhiteSpace(auth.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(auth.RefreshToken));
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(auth.AccessToken);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LeaveManagementDbContext>();
        var user = await db.Users.SingleAsync(user => user.Username == "employee.auth");
        var profile = await db.EmployeeProfiles.SingleAsync(profile => profile.UserId == user.Id);
        var refreshToken = await db.RefreshTokens.SingleAsync(token => token.UserId == user.Id);

        Assert.Equal(UserRole.Employee, user.Role);
        Assert.Equal(user.Id.ToString(), jwt.Claims.Single(claim => claim.Type == JwtRegisteredClaimNames.Sub).Value);
        Assert.Equal("employee.auth", jwt.Claims.Single(claim => claim.Type == "username").Value);
        Assert.Equal("Employee", jwt.Claims.Single(claim => claim.Type == "role").Value);
        Assert.True(BCrypt.Net.BCrypt.Verify("Blue-Kettle-42", user.PasswordHash));
        Assert.Equal("Ada", profile.FirstName);
        Assert.False(refreshToken.IsRevoked);
        Assert.Equal(TokenService.HashRefreshToken(auth.RefreshToken), refreshToken.TokenHash);
    }

    [Fact]
    public async Task Login_returns_refresh_token_in_body_and_http_only_cookie()
    {
        await factory.ResetDatabaseAsync();
        await SeedManagerAsync("manager.login", "Blue-Kettle-42");
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/login", new
        {
            username = "manager.login",
            password = "Blue-Kettle-42"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var auth = await ReadAuthResponseAsync(response);

        Assert.False(string.IsNullOrWhiteSpace(auth.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(auth.RefreshToken));
        Assert.True(response.Headers.TryGetValues("Set-Cookie", out var cookies));
        Assert.Contains(cookies, cookie => cookie.Contains("refreshToken=", StringComparison.Ordinal)
                                           && cookie.Contains("httponly", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Refresh_reads_body_token_rotates_refresh_token_and_revokes_old_token()
    {
        await factory.ResetDatabaseAsync();
        await SeedManagerAsync("manager.refresh", "Blue-Kettle-42");
        var client = factory.CreateClient();

        var login = await client.PostAsJsonAsync("/api/auth/login", new
        {
            username = "manager.refresh",
            password = "Blue-Kettle-42"
        });
        var loginAuth = await ReadAuthResponseAsync(login);

        var refresh = await client.PostAsJsonAsync("/api/auth/refresh", new
        {
            refreshToken = loginAuth.RefreshToken
        });

        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        var refreshedAuth = await ReadAuthResponseAsync(refresh);
        Assert.NotEqual(loginAuth.RefreshToken, refreshedAuth.RefreshToken);
        Assert.False(string.IsNullOrWhiteSpace(refreshedAuth.AccessToken));

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LeaveManagementDbContext>();
        var tokens = await db.RefreshTokens.OrderBy(token => token.CreatedAt).ToListAsync();

        Assert.Equal(2, tokens.Count);
        Assert.True(tokens[0].IsRevoked);
        Assert.False(tokens[1].IsRevoked);
        Assert.Equal(TokenService.HashRefreshToken(refreshedAuth.RefreshToken), tokens[1].TokenHash);
    }

    [Fact]
    public async Task Logout_revokes_refresh_token()
    {
        await factory.ResetDatabaseAsync();
        await SeedManagerAsync("manager.logout", "Blue-Kettle-42");
        var client = factory.CreateClient();

        var login = await client.PostAsJsonAsync("/api/auth/login", new
        {
            username = "manager.logout",
            password = "Blue-Kettle-42"
        });
        var auth = await ReadAuthResponseAsync(login);

        var logout = await client.PostAsJsonAsync("/api/auth/logout", new
        {
            refreshToken = auth.RefreshToken
        });

        Assert.Equal(HttpStatusCode.OK, logout.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LeaveManagementDbContext>();
        var token = await db.RefreshTokens.SingleAsync();

        Assert.True(token.IsRevoked);
    }

    [Fact]
    public async Task A_refresh_token_works_once_even_for_simultaneous_requests()
    {
        await factory.ResetDatabaseAsync();
        await SeedManagerAsync("manager.twice", "Blue-Kettle-42");
        // Without cookies, so every request sends the first token
        var client = factory.CreateClient(new() { HandleCookies = false });
        var login = await client.PostAsJsonAsync("/api/auth/login", new { username = "manager.twice", password = "Blue-Kettle-42" });
        var refreshToken = (await ReadAuthResponseAsync(login)).RefreshToken;

        var responses = await Task.WhenAll(
            Enumerable.Range(0, 5).Select(_ => client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken })));

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Equal(4, responses.Count(response => response.StatusCode == HttpStatusCode.Unauthorized));
    }

    [Fact]
    public async Task Register_rejects_unknown_expired_reused_or_wrong_role_invitation()
    {
        await factory.ResetDatabaseAsync();
        var client = factory.CreateClient();

        // Unknown invitation
        var unknown = await client.PostAsJsonAsync("/api/auth/register", new
        {
            username = "u1",
            password = "Blue-Kettle-42",
            registerKey = "DOES-NOT-EXIST",
            role = "Employee",
            firstName = "A",
            lastName = "B",
            department = "Eng"
        });
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);

        // Expired invitation
        var expiredCode = await factory.AddInvitationAsync(UserRole.Employee, expiresAt: DateTime.UtcNow.AddMinutes(-5));
        var expired = await client.PostAsJsonAsync("/api/auth/register", new
        {
            username = "u2",
            password = "Blue-Kettle-42",
            registerKey = expiredCode,
            role = "Employee",
            firstName = "A",
            lastName = "B",
            department = "Eng"
        });
        Assert.Equal(HttpStatusCode.BadRequest, expired.StatusCode);

        // Wrong role
        var managerCode = await factory.AddInvitationAsync(UserRole.Manager);
        var wrongRole = await client.PostAsJsonAsync("/api/auth/register", new
        {
            username = "u3",
            password = "Blue-Kettle-42",
            registerKey = managerCode,
            role = "Employee",
            firstName = "A",
            lastName = "B",
            department = "Eng"
        });
        Assert.Equal(HttpStatusCode.BadRequest, wrongRole.StatusCode);

        // Single-use: succeeds once, fails second time
        var first = await client.PostAsJsonAsync("/api/auth/register", new
        {
            username = "mgr.once",
            password = "Blue-Kettle-42",
            registerKey = managerCode,
            role = "Manager",
            firstName = "A",
            lastName = "B",
            department = "Eng"
        });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var second = await client.PostAsJsonAsync("/api/auth/register", new
        {
            username = "mgr.twice",
            password = "Blue-Kettle-42",
            registerKey = managerCode,
            role = "Manager",
            firstName = "A",
            lastName = "B",
            department = "Eng"
        });
        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
    }

    private async Task SeedManagerAsync(string username, string password)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LeaveManagementDbContext>();
        var userId = Guid.NewGuid();

        db.Users.Add(new User
        {
            Id = userId,
            Username = username,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
            Role = UserRole.Manager,
            CreatedAt = DateTime.UtcNow
        });
        db.ManagerProfiles.Add(new ManagerProfile
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            FirstName = "Test",
            LastName = "Manager",
            Department = "Engineering"
        });

        await db.SaveChangesAsync();
    }

    private static async Task<AuthResponseBody> ReadAuthResponseAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync();
        var apiResponse = JsonSerializer.Deserialize<ApiResponseBody<AuthResponseBody>>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(apiResponse);
        Assert.True(apiResponse.Success);
        Assert.NotNull(apiResponse.Data);
        return apiResponse.Data;
    }

    private sealed record AuthResponseBody(string AccessToken, string RefreshToken);

    private sealed record ApiResponseBody<T>(bool Success, T? Data, string? Message, string? Code);
}

