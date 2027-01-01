using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity;
using LeaveManagement.Identity.Domain;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace LeaveManagement.API.Tests.Auth;

public sealed class SessionTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>
{
    private const string Password = "Blue-Kettle-42";

    [Fact]
    public async Task A_used_token_that_comes_back_ends_its_session_and_no_other()
    {
        var user = await AddUserAsync();
        var client = NewClient();
        var stolen = await LoginAsync(client, user);
        var otherDevice = await LoginAsync(client, user);
        var next = await RefreshAsync(client, stolen);
        await factory.QueryAsync(db => db.RefreshTokens.Where(t => t.RotatedAt != null && t.UserId == user.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(t => t.RotatedAt, t => t.RotatedAt - AuthService.ReuseGrace)));

        Assert.Null(await RefreshAsync(client, stolen));
        Assert.Null(await RefreshAsync(client, next!));
        // Trying on and on does not fill the login history
        Assert.Null(await RefreshAsync(client, stolen));

        Assert.NotNull(await RefreshAsync(client, otherDevice));
        var attempt = Assert.Single(await factory.QueryAsync(db =>
            db.LoginAttempts.Where(a => a.UserId == user.Id && !a.Succeeded).ToListAsync()));
        Assert.Equal("RefreshTokenReused", attempt.FailureReason);
    }

    [Fact]
    public async Task Two_tabs_that_refresh_together_keep_the_session()
    {
        var user = await AddUserAsync();
        var client = NewClient();
        var token = await LoginAsync(client, user);

        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => RefreshAsync(client, token)));

        var next = Assert.Single(answers, answer => answer is not null);
        Assert.NotNull(await RefreshAsync(client, next!));
    }

    [Fact]
    public async Task A_token_from_before_a_logout_is_no_theft()
    {
        var user = await AddUserAsync();
        var client = NewClient();
        var token = await LoginAsync(client, user);
        await client.PostAsJsonAsync("/api/auth/logout", new { refreshToken = token });

        Assert.Null(await RefreshAsync(client, token));
        Assert.False(await factory.QueryAsync(db => db.LoginAttempts.AnyAsync(a => a.UserId == user.Id && !a.Succeeded)));
    }

    [Theory]
    [InlineData(null, 1)]
    [InlineData("30", 0)]
    [InlineData("0", 2)]
    public async Task Cleaning_up_keeps_what_is_still_needed(string? retentionDays, int keptAttempts)
    {
        var user = await AddUserAsync();
        var now = DateTime.UtcNow;
        await factory.QueryAsync(db =>
        {
            db.RefreshTokens.AddRange(Token("expired", now.AddMinutes(-1), false), Token("revoked", now.AddDays(1), true));
            db.PasswordResetTokens.Add(new PasswordResetToken
            {
                UserId = user.Id, TokenHash = $"{user.Id}", CreatedAt = now.AddDays(-1), ExpiresAt = now.AddMinutes(-1)
            });
            db.LoginAttempts.AddRange(Attempt(now.AddDays(-400)), Attempt(now.AddDays(-100)));
            return db.SaveChangesAsync();
        });
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["LOGIN_HISTORY_RETENTION_DAYS"] = retentionDays })
            .Build();

        await new IdentityCleanupService(
                factory.Services.GetRequiredService<IServiceScopeFactory>(),
                configuration,
                NullLogger<IdentityCleanupService>.Instance)
            .CleanUpAsync(CancellationToken.None);

        // A revoked one that has not expired still tells when somebody uses it again
        Assert.Equal($"revoked{user.Id}", await factory.QueryAsync(db =>
            db.RefreshTokens.Where(t => t.UserId == user.Id).Select(t => t.TokenHash).SingleAsync()));
        Assert.False(await factory.QueryAsync(db => db.PasswordResetTokens.AnyAsync(t => t.UserId == user.Id)));
        Assert.Equal(keptAttempts, await factory.QueryAsync(db => db.LoginAttempts.CountAsync(a => a.UserId == user.Id)));

        RefreshToken Token(string name, DateTime expiresAt, bool isRevoked) => new()
        {
            Id = Guid.NewGuid(), UserId = user.Id, FamilyId = Guid.NewGuid(), TokenHash = name + user.Id,
            ExpiresAt = expiresAt, IsRevoked = isRevoked, CreatedAt = now.AddDays(-7)
        };
        LoginAttempt Attempt(DateTime createdAt) => new()
        {
            Id = Guid.NewGuid(), UserId = user.Id, Username = user.Username, Succeeded = true, CreatedAt = createdAt
        };
    }

    [Fact]
    public async Task A_user_sees_the_devices_and_ends_one_of_them()
    {
        var user = await AddUserAsync();
        var phone = NewClient();
        phone.DefaultRequestHeaders.Add("User-Agent", "Phone");
        var laptop = NewClient();
        laptop.DefaultRequestHeaders.Add("User-Agent", "Laptop");
        var phoneToken = await LoginAsync(phone, user, signIn: true);
        // A session that goes on is still one device
        var laptopToken = await RefreshAsync(laptop, await LoginAsync(laptop, user, signIn: true));

        var sessions = (await (await laptop.GetAsync("/api/auth/sessions")).DataAsync()).EnumerateArray().ToList();
        Assert.Equal(["Laptop", "Phone"], sessions.Select(s => s.GetProperty("userAgent").GetString()));
        Assert.Equal([true, false], sessions.Select(s => s.GetProperty("isCurrent").GetBoolean()));
        Assert.True(sessions[0].GetProperty("startedAt").GetDateTime() < sessions[0].GetProperty("lastUsedAt").GetDateTime());

        var path = $"/api/auth/sessions/{sessions[1].GetProperty("id").GetGuid()}";
        var stranger = factory.ClientFor(await factory.AddEmployeeAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.DeleteAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await phone.GetAsync("/api/auth/sessions")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await laptop.DeleteAsync(path)).StatusCode);

        // At once, also for the access token that has not expired
        Assert.Equal(HttpStatusCode.Unauthorized, (await phone.GetAsync("/api/auth/sessions")).StatusCode);
        Assert.Null(await RefreshAsync(phone, phoneToken));
        Assert.Equal(HttpStatusCode.OK, (await laptop.GetAsync("/api/auth/sessions")).StatusCode);
        Assert.NotNull(await RefreshAsync(laptop, laptopToken!));
        Assert.Equal(HttpStatusCode.NotFound, (await laptop.DeleteAsync(path)).StatusCode);
    }

    /// <summary>Without cookies, which the API would take instead of the token in the body.</summary>
    private HttpClient NewClient() => factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

    private async Task<User> AddUserAsync()
    {
        var user = await factory.AddEmployeeAsync();
        var hash = BCrypt.Net.BCrypt.HashPassword(Password, workFactor: 4);
        await factory.QueryAsync(db => db.Users.Where(u => u.Id == user.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(u => u.PasswordHash, hash)));
        return user;
    }

    private static async Task<string> LoginAsync(HttpClient client, User user, bool signIn = false)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new { username = user.Username, password = Password });
        var tokens = await response.DataAsync();
        if (signIn)
        {
            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", tokens.GetProperty("accessToken").GetString());
        }

        return tokens.GetProperty("refreshToken").GetString()!;
    }

    /// <summary>The next token, or null when the session is over.</summary>
    private static async Task<string?> RefreshAsync(HttpClient client, string token)
    {
        var response = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = token });
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            return null;
        }

        return (await response.DataAsync()).GetProperty("refreshToken").GetString();
    }
}
