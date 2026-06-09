using System.Net;
using System.Net.Http.Json;
using System.IdentityModel.Tokens.Jwt;
using System.Text.Json;
using LeaveManagement.API.Data;
using LeaveManagement.API.Domain.Entities;
using LeaveManagement.API.Domain.Enums;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace LeaveManagement.API.Tests.Auth;

[Collection(IntegrationTestCollection.Name)]
public sealed class AuthEndpointTests : IClassFixture<AuthWebApplicationFactory>
{
    private readonly AuthWebApplicationFactory factory;

    public AuthEndpointTests(AuthWebApplicationFactory factory)
    {
        this.factory = factory;
    }

    [Fact]
    public async Task Register_creates_employee_profile_and_returns_access_and_refresh_tokens()
    {
        await factory.ResetDatabaseAsync();
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/register", new
        {
            username = "employee.auth",
            password = "Employee@123",
            registerKey = "invite-1",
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
        Assert.True(BCrypt.Net.BCrypt.Verify("Employee@123", user.PasswordHash));
        Assert.Equal("Ada", profile.FirstName);
        Assert.False(refreshToken.IsRevoked);
        Assert.True(BCrypt.Net.BCrypt.Verify(auth.RefreshToken, refreshToken.TokenHash));
    }

    [Fact]
    public async Task Login_returns_refresh_token_in_body_and_http_only_cookie()
    {
        await factory.ResetDatabaseAsync();
        await SeedManagerAsync("manager.login", "Manager@123");
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/login", new
        {
            username = "manager.login",
            password = "Manager@123"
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
        await SeedManagerAsync("manager.refresh", "Manager@123");
        var client = factory.CreateClient();

        var login = await client.PostAsJsonAsync("/api/auth/login", new
        {
            username = "manager.refresh",
            password = "Manager@123"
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
        Assert.True(BCrypt.Net.BCrypt.Verify(refreshedAuth.RefreshToken, tokens[1].TokenHash));
    }

    [Fact]
    public async Task Logout_revokes_refresh_token()
    {
        await factory.ResetDatabaseAsync();
        await SeedManagerAsync("manager.logout", "Manager@123");
        var client = factory.CreateClient();

        var login = await client.PostAsJsonAsync("/api/auth/login", new
        {
            username = "manager.logout",
            password = "Manager@123"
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

public sealed class AuthWebApplicationFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private SqliteConnection? connection;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("JWT_SECRET", "test-secret-key-minimum-32-characters-long");
        builder.UseSetting("JWT_ISSUER", "LeaveManagementAPI");
        builder.UseSetting("JWT_AUDIENCE", "LeaveManagementClient");
        builder.UseSetting("JWT_EXPIRY_MINUTES", "60");
        builder.UseSetting("REFRESH_TOKEN_EXPIRY_DAYS", "7");

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions>();
            services.RemoveAll<DbContextOptions<LeaveManagementDbContext>>();
            services.RemoveAll<IHostedService>();

            connection = new SqliteConnection("DataSource=:memory:");
            connection.Open();

            services.AddDbContext<LeaveManagementDbContext>(options => options.UseSqlite(connection));
        });
    }

    public async Task InitializeAsync()
    {
        await ResetDatabaseAsync();
    }

    public new async Task DisposeAsync()
    {
        if (connection is not null)
        {
            await connection.DisposeAsync();
        }
    }

    public async Task ResetDatabaseAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LeaveManagementDbContext>();
        await db.Database.EnsureDeletedAsync();
        await db.Database.EnsureCreatedAsync();
    }
}
