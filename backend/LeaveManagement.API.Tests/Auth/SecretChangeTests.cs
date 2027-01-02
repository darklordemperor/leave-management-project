using System.Net;
using System.Net.Http.Headers;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LeaveManagement.API.Tests.Auth;

public sealed class SecretChangeTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>
{
    private const string Old = "test-secret-key-minimum-32-characters-long";
    private const string New = "another-secret-key-minimum-32-characters";

    [Theory]
    [InlineData(Old, HttpStatusCode.OK)]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    [InlineData("", HttpStatusCode.Unauthorized)]
    public async Task A_token_from_before_the_change_works_while_the_old_secret_is_known(
        string? previous, HttpStatusCode expected)
    {
        var employee = await factory.AddEmployeeAsync();
        var oldToken = factory.Services.GetRequiredService<TokenService>().CreateAccessToken(employee);
        await using var changed = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("JWT_SECRET", New);
            builder.UseSetting("JWT_SECRET_PREVIOUS", previous);
        });

        Assert.Equal(expected, await StatusAsync(oldToken));
        Assert.Equal(
            HttpStatusCode.OK,
            await StatusAsync(changed.Services.GetRequiredService<TokenService>().CreateAccessToken(employee)));

        async Task<HttpStatusCode> StatusAsync(string token)
        {
            using var client = changed.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return (await client.GetAsync("/api/notifications")).StatusCode;
        }
    }

    [Fact]
    public async Task New_tokens_are_never_signed_with_the_old_secret()
    {
        var employee = await factory.AddEmployeeAsync();
        var token = new TokenService(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["JWT_SECRET"] = New, ["JWT_SECRET_PREVIOUS"] = Old })
            .Build()).CreateAccessToken(employee);

        // This instance only knows the old one
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/notifications")).StatusCode);
    }
}
