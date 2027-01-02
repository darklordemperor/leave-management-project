using System.Net;
using System.Net.Http.Json;
using LeaveManagement.API.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Moq;

namespace LeaveManagement.API.Tests.Auth;

public sealed class FirstPasswordTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>
{
    [Fact]
    public async Task In_production_the_first_admin_has_to_replace_the_published_password()
    {
        using var production = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production"));
        var client = production.CreateClient();

        var refused = await LoginAsync("Admin@123", null);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal("PASSWORD_CHANGE_REQUIRED", await refused.ErrorCodeAsync());
        Assert.Equal("PASSWORD_CHANGE_REQUIRED", await (await LoginAsync("Admin@123", "Admin@123")).ErrorCodeAsync());
        Assert.Equal("PASSWORD_CHANGE_REQUIRED", await (await LoginAsync("Admin@123", "short")).ErrorCodeAsync());
        // Whoever does not know the password learns nothing about it
        Assert.Equal("INVALID_CREDENTIALS", await (await LoginAsync("Wrong@1234", "Better@1234")).ErrorCodeAsync());

        Assert.Equal(HttpStatusCode.OK, (await LoginAsync("Admin@123", "Better@1234")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync("Better@1234", null)).StatusCode);
        Assert.Equal("INVALID_CREDENTIALS", await (await LoginAsync("Admin@123", null)).ErrorCodeAsync());

        Task<HttpResponseMessage> LoginAsync(string password, string? newPassword) =>
            client.PostAsJsonAsync("/api/auth/login", new { username = "hradmin", password, newPassword });
    }

    [Theory]
    [InlineData("Production", null, "a good password", false)]
    [InlineData("Production", "too short", "a good password", false)]
    [InlineData("Production", "your-super-secret-key-minimum-32-characters", "a good password", false)]
    [InlineData("Production", "replace-with-a-minimum-32-character-secret", "a good password", false)]
    [InlineData("Staging", "0123456789012345678901234567890123", "your_database_password", false)]
    [InlineData("Production", "0123456789012345678901234567890123", null, false)]
    [InlineData("Production", "0123456789012345678901234567890123", "a good password", true)]
    [InlineData("Docker", null, null, true)]
    public void Only_a_local_environment_starts_with_published_secrets(
        string environment, string? jwtSecret, string? postgresPassword, bool starts)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["JWT_SECRET"] = jwtSecret,
                ["POSTGRES_PASSWORD"] = postgresPassword
            })
            .Build();
        var host = Mock.Of<IHostEnvironment>(e => e.EnvironmentName == environment);

        var error = Record.Exception(() => ProductionSecrets.Check(host, configuration));

        Assert.Equal(starts, error is null);
    }

    [Theory]
    [InlineData("the-secret-from-before-the-change-1", "the-secret-from-before-the-change-1", true)]
    // The codes of authenticator apps would stop working
    [InlineData("the-secret-from-before-the-change-1", null, false)]
    [InlineData("too short", "the-secret-from-before-the-change-1", false)]
    [InlineData("0123456789012345678901234567890123", "the-secret-from-before-the-change-1", false)]
    [InlineData("your-super-secret-key-minimum-32-characters", "the-secret-from-before-the-change-1", false)]
    public void The_secret_from_before_has_to_be_a_real_one_and_keep_encrypting(
        string previous, string? twoFactorKey, bool starts)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["JWT_SECRET"] = "0123456789012345678901234567890123",
                ["JWT_SECRET_PREVIOUS"] = previous,
                ["TWO_FACTOR_KEY"] = twoFactorKey,
                ["POSTGRES_PASSWORD"] = "a good password"
            })
            .Build();
        var production = Mock.Of<IHostEnvironment>(e => e.EnvironmentName == "Production");

        Assert.Equal(starts, Record.Exception(() => ProductionSecrets.Check(production, configuration)) is null);
    }
}
