using System.Net;
using System.Net.Http.Json;
using LeaveManagement.API.Data;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Identity.Domain;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LeaveManagement.API.Tests.Auth;

public sealed class CompanySignInTests : IAsyncLifetime
{
    private const string Password = "Blue-Kettle-42";
    private StandInProvider provider = null!;
    private LeaveApiFactory factory = null!;

    public async Task InitializeAsync()
    {
        provider = await StandInProvider.StartAsync();
        factory = new LeaveApiFactory
        {
            Settings = new Dictionary<string, string>
            {
                ["APP_BASE_URL"] = "http://localhost",
                ["OIDC_AUTHORITY"] = provider.Url,
                ["OIDC_CLIENT_ID"] = StandInProvider.ClientId,
                ["OIDC_CLIENT_SECRET"] = StandInProvider.ClientSecret,
                ["OIDC_NAME"] = "Stand-in"
            }
        };
        await factory.InitializeAsync();
    }

    public async Task DisposeAsync()
    {
        await factory.DisposeAsync();
        await provider.DisposeAsync();
    }

    [Fact]
    public async Task Who_connected_the_account_signs_in_with_it()
    {
        var user = await AddUserAsync();
        var settings = await (await NewBrowser().GetAsync("/api/auth/company")).DataAsync();
        Assert.Equal((true, "Stand-in"), (settings.GetProperty("isEnabled").GetBoolean(), settings.GetProperty("name").GetString()));
        Assert.Equal("/auth/login?company=COMPANY_ACCOUNT_NOT_LINKED", await SignInAsync(NewBrowser()));

        Assert.Equal("/dashboard?company=LINKED", await LinkAsync(user));
        var browser = NewBrowser();
        Assert.Equal("/dashboard", await SignInAsync(browser));

        var session = await (await browser.PostAsJsonAsync("/api/auth/refresh", new { })).DataAsync();
        Assert.NotEmpty(session.GetProperty("accessToken").GetString()!);
        var attempts = await factory.QueryAsync(db => db.LoginAttempts.OrderBy(attempt => attempt.CreatedAt).ToListAsync());
        Assert.Equal([false, true], attempts.Select(attempt => attempt.Succeeded));

        var signedIn = factory.ClientFor(user);
        var link = await (await signedIn.GetAsync("/api/auth/company/link")).DataAsync();
        Assert.Equal("ann@company.test", link.GetProperty("email").GetString());
        (await signedIn.DeleteAsync("/api/auth/company/link")).EnsureSuccessStatusCode();
        Assert.Equal("/auth/login?company=COMPANY_ACCOUNT_NOT_LINKED", await SignInAsync(NewBrowser()));
    }

    [Fact]
    public async Task One_company_account_is_for_one_user_and_needs_the_password()
    {
        var (first, second) = (await AddUserAsync(), await AddUserAsync());
        await LinkAsync(first);

        Assert.Equal("/dashboard?company=COMPANY_ACCOUNT_IN_USE", await LinkAsync(second));
        var wrong = await factory.ClientFor(second).PostAsJsonAsync("/api/auth/company/link", new { currentPassword = "wrong" });
        Assert.Equal("WRONG_PASSWORD", await wrong.ErrorCodeAsync());

        // Another account of the same user replaces the first one
        provider.Subject = "subject-2";
        Assert.Equal("/dashboard?company=LINKED", await LinkAsync(first));
        provider.Subject = "subject-1";
        Assert.Equal("/dashboard?company=LINKED", await LinkAsync(second));
    }

    [Fact]
    public async Task Deactivated_users_stay_out()
    {
        var user = await AddUserAsync();
        await LinkAsync(user);
        await factory.QueryAsync(db => db.Users.Where(u => u.Id == user.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(u => u.IsActive, false)));

        Assert.Equal("/auth/login?company=ACCOUNT_DEACTIVATED", await SignInAsync(NewBrowser()));
    }

    [Fact]
    public async Task A_new_password_disconnects_the_account()
    {
        var user = await AddUserAsync();
        await LinkAsync(user);

        (await factory.ClientFor(user).PostAsJsonAsync(
            "/api/auth/change-password", new { currentPassword = Password, newPassword = "Green-Kettle-43" })).EnsureSuccessStatusCode();

        Assert.Equal("/auth/login?company=COMPANY_ACCOUNT_NOT_LINKED", await SignInAsync(NewBrowser()));
    }

    [Theory]
    [InlineData("issuer")]
    [InlineData("audience")]
    [InlineData("nonce")]
    [InlineData("expired")]
    [InlineData("key")]
    [InlineData("challenge")]
    [InlineData("state")]
    [InlineData("code")]
    [InlineData("cookie")]
    public async Task Nothing_wrong_is_accepted(string wrong)
    {
        await LinkAsync(await AddUserAsync());
        switch (wrong)
        {
            case "issuer": provider.Issuer = "http://somebody.else"; break;
            case "audience": provider.Audience = "another-app"; break;
            case "expired": provider.ValidFor = TimeSpan.FromMinutes(-10); break;
            case "key": provider.UsesForeignKey = true; break;
        }

        var browser = NewBrowser();
        var state = await StartAsync(browser, "/api/auth/company/start");
        if (wrong == "nonce")
        {
            provider.Nonce = "of another sign-in";
        }
        else if (wrong == "challenge")
        {
            provider.Challenge = "of another sign-in";
        }

        var answer = await ReturnAsync(
            wrong == "cookie" ? NewBrowser() : browser,
            wrong == "state" ? "made-up" : state,
            wrong == "code" ? "bad-code" : "good-code");

        Assert.Equal("/auth/login?company=COMPANY_SIGN_IN_FAILED", answer);
    }

    [Fact]
    public async Task Without_settings_there_is_no_company_sign_in()
    {
        await using var plain = factory.WithWebHostBuilder(builder => builder.UseSetting("OIDC_CLIENT_SECRET", ""));
        using var client = plain.CreateClient();

        Assert.False((await (await client.GetAsync("/api/auth/company")).DataAsync()).GetProperty("isEnabled").GetBoolean());
        var start = await client.PostAsync("/api/auth/company/start", null);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, start.StatusCode);
        Assert.Equal("COMPANY_SIGN_IN_UNAVAILABLE", await start.ErrorCodeAsync());
    }

    private HttpClient NewBrowser()
    {
        return factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });
    }

    private async Task<string> SignInAsync(HttpClient browser)
    {
        return await ReturnAsync(browser, await StartAsync(browser, "/api/auth/company/start"), "good-code");
    }

    private async Task<string> LinkAsync(User user)
    {
        var browser = NewBrowser();
        browser.DefaultRequestHeaders.Authorization = factory.ClientFor(user).DefaultRequestHeaders.Authorization;
        return await ReturnAsync(browser, await StartAsync(browser, "/api/auth/company/link"), "good-code");
    }

    /// <summary>Goes to the provider, and returns the state from the address.</summary>
    private async Task<string> StartAsync(HttpClient browser, string path)
    {
        var start = await browser.PostAsJsonAsync(path, new { currentPassword = Password });
        var url = new Uri((await start.DataAsync()).GetProperty("url").GetString()!);
        Assert.Equal($"{provider.Url}/authorize", url.GetLeftPart(UriPartial.Path));
        var query = QueryHelpers.ParseQuery(url.Query);
        Assert.Equal("http://localhost/api/auth/company/callback", query["redirect_uri"].ToString());
        provider.Nonce = query["nonce"];
        provider.Challenge = query["code_challenge"];
        return query["state"].ToString();
    }

    private static async Task<string> ReturnAsync(HttpClient browser, string state, string code)
    {
        var response = await browser.GetAsync($"/api/auth/company/callback?code={code}&state={Uri.EscapeDataString(state)}");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return response.Headers.Location!.ToString();
    }

    private async Task<User> AddUserAsync()
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            Username = $"company.{Guid.NewGuid():N}",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(Password, 4),
            Role = UserRole.HRAdmin,
            CreatedAt = DateTime.UtcNow
        };
        await factory.QueryAsync(async db =>
        {
            db.Users.Add(user);
            return await db.SaveChangesAsync();
        });
        return user;
    }
}
