using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity;
using LeaveManagement.Identity.Domain;
using LeaveManagement.Notifications;
using LeaveManagement.Notifications.Domain;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LeaveManagement.API.Tests.Auth;

public sealed partial class PasswordResetTests : IClassFixture<LeaveApiFactory>
{
    private const string OldPassword = "OldPassword@1";
    private const string NewPassword = "NewPassword@1";
    private const string Address = "pat@example.com";

    private readonly LeaveApiFactory factory;
    private readonly WebApplicationFactory<Program> app;
    private readonly List<(string Address, string Text)> emails = [];

    public PasswordResetTests(LeaveApiFactory factory)
    {
        this.factory = factory;
        app = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("APP_BASE_URL", "https://leave.example.com/");
            builder.UseSetting("SMTP_HOST", "nowhere");
            builder.ConfigureTestServices(services =>
                services.AddSingleton<INotificationEmailSender>(new FakeSender(emails)));
        });
    }

    [Fact]
    public async Task The_link_sets_a_new_password_once_and_ends_sessions_and_a_lockout()
    {
        var user = await AddUserAsync(Address, lockedUntil: DateTime.UtcNow.AddMinutes(10));
        var client = app.CreateClient();

        await AskAsync(client, user.Username);
        var email = Assert.Single(emails);
        Assert.Equal(Address, email.Address);
        Assert.Contains("https://leave.example.com/auth/reset-password#token=", email.Text);

        Assert.Equal(HttpStatusCode.OK, (await ResetAsync(client, TokenOf(email.Text), NewPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, user.Username, NewPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, user.Username, OldPassword)).StatusCode);

        var again = await ResetAsync(client, TokenOf(email.Text), "Another@1234");
        Assert.Equal("INVALID_RESET_TOKEN", await again.ErrorCodeAsync());
        Assert.False(await factory.QueryAsync(db => db.RefreshTokens.AnyAsync(t => t.UserId == user.Id && t.TokenHash.StartsWith("old-") && !t.IsRevoked)));
    }

    [Fact]
    public async Task The_answer_is_the_same_for_unknown_deactivated_and_unreachable_users()
    {
        var known = await AddUserAsync(Address);
        var deactivated = await AddUserAsync(Address, isActive: false);
        var unreachable = await AddUserAsync(null);
        var client = app.CreateClient();

        var answers = new HashSet<string>();
        foreach (var username in new[] { known.Username, deactivated.Username, unreachable.Username, "nobody" })
        {
            var response = await client.PostAsJsonAsync("/api/auth/forgot-password", new { username });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            answers.Add(await response.Content.ReadAsStringAsync());
        }

        Assert.Single(answers);
        await SendWaitingAsync();
        Assert.Single(emails);
    }

    [Fact]
    public async Task Somebody_who_asks_again_at_once_gets_no_second_email_and_a_later_link_replaces_the_first()
    {
        var user = await AddUserAsync(Address);
        var client = app.CreateClient();
        await AskAsync(client, user.Username);
        await AskAsync(client, user.Username);
        var first = TokenOf(Assert.Single(emails).Text);

        await ChangeTokenAsync(user, token => token.CreatedAt -= PasswordResetService.MinInterval);
        await AskAsync(client, user.Username);

        Assert.Equal(2, emails.Count);
        Assert.Equal(HttpStatusCode.BadRequest, (await ResetAsync(client, first, NewPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ResetAsync(client, TokenOf(emails[1].Text), NewPassword)).StatusCode);
    }

    [Fact]
    public async Task An_expired_link_and_one_of_a_user_deactivated_meanwhile_do_not_work()
    {
        var client = app.CreateClient();
        var late = await AddUserAsync(Address);
        await AskAsync(client, late.Username);
        await ChangeTokenAsync(late, token => token.ExpiresAt = DateTime.UtcNow.AddSeconds(-1));
        Assert.Equal("INVALID_RESET_TOKEN", await (await ResetAsync(client, TokenOf(emails[0].Text), NewPassword)).ErrorCodeAsync());

        var gone = await AddUserAsync(Address);
        await AskAsync(client, gone.Username);
        await factory.QueryAsync(db => db.Users.Where(u => u.Id == gone.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(u => u.IsActive, false)));
        Assert.Equal("INVALID_RESET_TOKEN", await (await ResetAsync(client, TokenOf(emails[1].Text), NewPassword)).ErrorCodeAsync());
    }

    [Fact]
    public async Task A_weak_password_does_not_use_up_the_link()
    {
        var user = await AddUserAsync(Address);
        var client = app.CreateClient();
        await AskAsync(client, user.Username);
        var token = TokenOf(emails[0].Text);

        Assert.Equal("PASSWORD_CHANGE_FAILED", await (await ResetAsync(client, token, "short")).ErrorCodeAsync());
        Assert.Equal(HttpStatusCode.OK, (await ResetAsync(client, token, NewPassword)).StatusCode);
    }

    [Fact]
    public async Task Only_somebody_with_the_password_can_change_where_links_go()
    {
        var user = await AddUserAsync(Address);
        var client = factory.ClientFor(user);

        Assert.Equal("CURRENT_PASSWORD_REQUIRED", await (await SaveAsync("thief@example.com", null)).ErrorCodeAsync());
        Assert.Equal("CURRENT_PASSWORD_REQUIRED", await (await SaveAsync("thief@example.com", "wrong")).ErrorCodeAsync());
        Assert.Equal("CURRENT_PASSWORD_REQUIRED", await (await SaveAsync(null, null)).ErrorCodeAsync());
        Assert.Equal(HttpStatusCode.OK, (await SaveAsync(Address, null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SaveAsync("new@example.com", OldPassword)).StatusCode);

        Task<HttpResponseMessage> SaveAsync(string? emailAddress, string? currentPassword)
        {
            return client.PutAsJsonAsync(
                "/api/notifications/preferences",
                new { emailEnabled = false, emailAddress, language = "th", currentPassword });
        }
    }

    private async Task AskAsync(HttpClient client, string username)
    {
        (await client.PostAsJsonAsync("/api/auth/forgot-password", new { username })).EnsureSuccessStatusCode();
        await SendWaitingAsync();
    }

    private Task SendWaitingAsync()
    {
        return app.Services.GetRequiredService<PasswordResetWorker>().SendWaitingAsync(CancellationToken.None);
    }

    private static Task<HttpResponseMessage> ResetAsync(HttpClient client, string token, string newPassword)
    {
        return client.PostAsJsonAsync("/api/auth/reset-password", new { token, newPassword });
    }

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string username, string password)
    {
        return client.PostAsJsonAsync("/api/auth/login", new { username, password });
    }

    private async Task<User> AddUserAsync(string? address, bool isActive = true, DateTime? lockedUntil = null)
    {
        var user = await factory.AddEmployeeAsync();
        await factory.QueryAsync(async db =>
        {
            var saved = await db.Users.SingleAsync(u => u.Id == user.Id);
            saved.PasswordHash = BCrypt.Net.BCrypt.HashPassword(OldPassword, workFactor: 4);
            saved.IsActive = isActive;
            saved.LockoutEndUtc = lockedUntil;
            db.RefreshTokens.Add(new RefreshToken
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                TokenHash = $"old-{Guid.NewGuid()}",
                ExpiresAt = DateTime.UtcNow.AddDays(1),
                CreatedAt = DateTime.UtcNow
            });
            if (address is not null)
            {
                // Off, because a password reset is no notification
                db.NotificationPreferences.Add(new NotificationPreference
                {
                    UserId = user.Id,
                    EmailEnabled = false,
                    EmailAddress = address,
                    UpdatedAt = DateTime.UtcNow
                });
            }

            return await db.SaveChangesAsync();
        });
        return user;
    }

    private Task<int> ChangeTokenAsync(User user, Action<PasswordResetToken> change)
    {
        return factory.QueryAsync(async db =>
        {
            change(await db.PasswordResetTokens.SingleAsync(token => token.UserId == user.Id));
            return await db.SaveChangesAsync();
        });
    }

    private static string TokenOf(string text) => TokenInLink().Match(text).Groups[1].Value;

    [GeneratedRegex("#token=([0-9A-F]{64})")]
    private static partial Regex TokenInLink();

    private sealed class FakeSender(List<(string, string)> emails) : INotificationEmailSender
    {
        public Task SendAsync(
            string toAddress, string subject, string plainTextBody, string htmlBody, CancellationToken cancellationToken)
        {
            emails.Add((toAddress, plainTextBody));
            return Task.CompletedTask;
        }
    }
}
