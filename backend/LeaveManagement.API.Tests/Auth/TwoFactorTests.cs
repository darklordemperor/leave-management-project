using System.Net;
using System.Net.Http.Json;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity;
using LeaveManagement.Identity.Domain;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.API.Tests.Auth;

public sealed class TwoFactorTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>
{
    private const string Password = "Blue-Kettle-42";

    [Theory]
    [InlineData(59, "287082")]
    [InlineData(1111111109, "081804")]
    [InlineData(2000000000, "279037")]
    public void Codes_match_the_examples_of_the_standard(long seconds, string expected)
    {
        var time = DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime;

        Assert.Equal(expected, Totp.CodeAt("12345678901234567890"u8.ToArray(), Totp.StepAt(time)));
        Assert.Equal("MZXW6YTBOI", Totp.Base32("foobar"u8));
    }

    [Fact]
    public async Task Signing_in_needs_a_code_that_works_once()
    {
        var user = await AddManagerAsync();
        var client = factory.ClientFor(user);
        var (secret, step, recoveryCodes) = await TurnOnAsync(client);

        Assert.Equal("TWO_FACTOR_REQUIRED", await (await LoginAsync(user, null)).ErrorCodeAsync());
        // The one that turned it on is used up
        Assert.Equal("TWO_FACTOR_INVALID", await (await LoginAsync(user, CodeOf(secret, step))).ErrorCodeAsync());
        // A phone may be one step ahead
        var next = CodeOf(secret, step + 1);
        var answers = await Task.WhenAll(LoginAsync(user, next), LoginAsync(user, next));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Unauthorized], answers.Select(a => a.StatusCode).Order());

        Assert.Equal(8, recoveryCodes.Distinct().Count());
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(user, recoveryCodes[0].ToLowerInvariant())).StatusCode);
        Assert.Equal("TWO_FACTOR_INVALID", await (await LoginAsync(user, recoveryCodes[0])).ErrorCodeAsync());
        var status = await (await client.GetAsync("/api/auth/two-factor")).DataAsync();
        Assert.True(status.GetProperty("enabled").GetBoolean());
        Assert.Equal(7, status.GetProperty("recoveryCodesLeft").GetInt32());
    }

    [Fact]
    public async Task Wrong_codes_lock_the_account_and_only_the_right_password_gets_that_far()
    {
        var user = await AddManagerAsync();
        var (_, _, recoveryCodes) = await TurnOnAsync(factory.ClientFor(user));

        Assert.Equal("INVALID_CREDENTIALS", await (await LoginAsync(user, recoveryCodes[0], "wrong")).ErrorCodeAsync());
        for (var attempt = 2; attempt < 5; attempt++)
        {
            Assert.Equal("TWO_FACTOR_INVALID", await (await LoginAsync(user, "wrong")).ErrorCodeAsync());
        }

        Assert.Equal("ACCOUNT_LOCKED", await (await LoginAsync(user, "wrong")).ErrorCodeAsync());
        Assert.Equal("ACCOUNT_LOCKED", await (await LoginAsync(user, recoveryCodes[0])).ErrorCodeAsync());
    }

    [Fact]
    public async Task Turning_it_on_or_off_needs_more_than_a_session()
    {
        var user = await AddManagerAsync();
        var client = factory.ClientFor(user);
        Assert.Equal("CURRENT_PASSWORD_REQUIRED", await (await SetUpAsync(client, "wrong")).ErrorCodeAsync());
        Assert.Equal("TWO_FACTOR_INVALID", await (await EnableAsync(client, "000000")).ErrorCodeAsync());

        // Set up but not turned on yet
        await SetUpAsync(client, Password);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(user, null)).StatusCode);

        var (_, _, recoveryCodes) = await TurnOnAsync(client);
        Assert.Equal("TWO_FACTOR_ALREADY_ON", await (await SetUpAsync(client, Password)).ErrorCodeAsync());
        Assert.Equal("CURRENT_PASSWORD_REQUIRED", await (await DisableAsync(client, "wrong", recoveryCodes[0])).ErrorCodeAsync());
        Assert.Equal("TWO_FACTOR_INVALID", await (await DisableAsync(client, Password, "000000")).ErrorCodeAsync());
        Assert.Equal(HttpStatusCode.OK, (await DisableAsync(client, Password, recoveryCodes[0])).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(user, null)).StatusCode);
    }

    [Fact]
    public async Task HR_turns_it_off_for_somebody_else_who_lost_the_phone()
    {
        var user = await AddManagerAsync();
        await TurnOnAsync(factory.ClientFor(user));
        var admin = await factory.HrAdminClientAsync();
        var path = $"/api/admin/users/{user.Id}/two-factor/reset";

        Assert.Equal(HttpStatusCode.Forbidden, (await factory.ClientFor(user).PostAsync(path, null)).StatusCode);
        var own = await admin.PostAsync($"/api/admin/users/{IdentityModel.SeedHrAdminId}/two-factor/reset", null);
        Assert.Equal("OWN_TWO_FACTOR", await own.ErrorCodeAsync());
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync(path, null)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(user, null)).StatusCode);
        Assert.False(await factory.QueryAsync(db => db.RecoveryCodes.AnyAsync(code => code.UserId == user.Id)));
    }

    [Fact]
    public async Task The_database_does_not_show_the_secret()
    {
        var user = await AddManagerAsync();
        var (secret, _, recoveryCodes) = await TurnOnAsync(factory.ClientFor(user));

        var saved = await factory.QueryAsync(db => db.Users.SingleAsync(u => u.Id == user.Id));
        var hashes = await factory.QueryAsync(db =>
            db.RecoveryCodes.Where(code => code.UserId == user.Id).Select(code => code.CodeHash).ToListAsync());

        Assert.NotEqual(Convert.ToBase64String(FromBase32(secret)), saved.TwoFactorSecret);
        Assert.DoesNotContain(hashes, hash => recoveryCodes.Any(code => hash.Contains(code.Replace("-", ""))));
    }

    private async Task<User> AddManagerAsync()
    {
        var user = await factory.AddManagerAsync();
        var hash = BCrypt.Net.BCrypt.HashPassword(Password, workFactor: 4);
        await factory.QueryAsync(db => db.Users.Where(u => u.Id == user.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(u => u.PasswordHash, hash)));
        return user;
    }

    private static async Task<(string Secret, long Step, string[] RecoveryCodes)> TurnOnAsync(HttpClient client)
    {
        var setup = await (await SetUpAsync(client, Password)).DataAsync();
        var secret = setup.GetProperty("secret").GetString()!;
        Assert.StartsWith("otpauth://totp/Leave%20Management:", setup.GetProperty("uri").GetString());
        var step = Totp.StepAt(DateTime.UtcNow);
        var enabled = await (await EnableAsync(client, CodeOf(secret, step))).DataAsync();
        return (secret, step, [.. enabled.GetProperty("recoveryCodes").EnumerateArray().Select(code => code.GetString()!)]);
    }

    private static Task<HttpResponseMessage> SetUpAsync(HttpClient client, string currentPassword) =>
        client.PostAsJsonAsync("/api/auth/two-factor/setup", new { currentPassword });

    private static Task<HttpResponseMessage> EnableAsync(HttpClient client, string code) =>
        client.PostAsJsonAsync("/api/auth/two-factor/enable", new { code });

    private static Task<HttpResponseMessage> DisableAsync(HttpClient client, string currentPassword, string code) =>
        client.PostAsJsonAsync("/api/auth/two-factor/disable", new { currentPassword, code });

    private Task<HttpResponseMessage> LoginAsync(User user, string? code, string password = Password) =>
        factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { username = user.Username, password, code });

    private static string CodeOf(string secret, long step) => Totp.CodeAt(FromBase32(secret), step);

    private static byte[] FromBase32(string text)
    {
        var bits = string.Concat(text.Select(c => Convert.ToString("ABCDEFGHIJKLMNOPQRSTUVWXYZ234567".IndexOf(c), 2).PadLeft(5, '0')));
        return [.. Enumerable.Range(0, bits.Length / 8).Select(i => Convert.ToByte(bits.Substring(i * 8, 8), 2))];
    }
}
