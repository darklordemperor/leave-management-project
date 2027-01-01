using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace LeaveManagement.API.Tests.Infrastructure;

/// <summary>A small OpenID Connect provider on this computer, in place of Microsoft or Google.</summary>
public sealed class StandInProvider : IAsyncDisposable
{
    public const string ClientId = "leave-app";
    public const string ClientSecret = "stand-in-secret";
    private readonly WebApplication app;
    private RsaSecurityKey key = NewKey("one");

    private StandInProvider(WebApplication app) => this.app = app;

    public string Url { get; private set; } = "";
    public string Issuer { get; set; } = "";
    public string Audience { get; set; } = ClientId;
    public string Subject { get; set; } = "subject-1";

    /// <summary>What the browser brought to the sign-in page, which a test sets from the address.</summary>
    public string? Nonce { get; set; }
    public string? Challenge { get; set; }
    public TimeSpan ValidFor { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>Signs with a key that nobody can find out about.</summary>
    public bool UsesForeignKey { get; set; }

    public static async Task<StandInProvider> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var provider = new StandInProvider(builder.Build());
        provider.Map();
        await provider.app.StartAsync();
        provider.Url = provider.app.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        provider.Issuer = provider.Url;
        return provider;
    }

    public void ChangeKey() => key = NewKey("two");

    public ValueTask DisposeAsync() => app.DisposeAsync();

    private void Map()
    {
        app.MapGet("/.well-known/openid-configuration", () => Results.Json(new Dictionary<string, object>
        {
            ["issuer"] = Url,
            ["authorization_endpoint"] = $"{Url}/authorize",
            ["token_endpoint"] = $"{Url}/token",
            ["jwks_uri"] = $"{Url}/keys"
        }));
        app.MapGet("/keys", () =>
        {
            var parameters = key.Rsa.ExportParameters(false);
            return Results.Json(new
            {
                keys = new[]
                {
                    new
                    {
                        kty = "RSA",
                        use = "sig",
                        kid = key.KeyId,
                        n = Base64UrlEncoder.Encode(parameters.Modulus),
                        e = Base64UrlEncoder.Encode(parameters.Exponent)
                    }
                }
            });
        });
        app.MapPost("/token", async (HttpRequest request) =>
        {
            var form = await request.ReadFormAsync();
            var challenge = Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(form["code_verifier"].ToString())));
            return form["code"] == "good-code" && form["client_secret"] == ClientSecret && challenge == Challenge
                ? Results.Json(new { id_token = CreateToken(), token_type = "Bearer" })
                : Results.BadRequest(new { error = "invalid_grant" });
        });
    }

    private string CreateToken()
    {
        var now = DateTime.UtcNow;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Audience,
            IssuedAt = now.AddHours(-1),
            NotBefore = now.AddHours(-1),
            Expires = now + ValidFor,
            Claims = new Dictionary<string, object>
            {
                ["sub"] = Subject,
                ["nonce"] = Nonce ?? "",
                ["email"] = "ann@company.test"
            },
            SigningCredentials = new SigningCredentials(
                UsesForeignKey ? NewKey(key.KeyId) : key, SecurityAlgorithms.RsaSha256)
        });
    }

    private static RsaSecurityKey NewKey(string id) => new(RSA.Create(2048)) { KeyId = id };
}
