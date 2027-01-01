using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LeaveManagement.Shared.Api;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace LeaveManagement.Identity;

/// <summary>Who somebody is at the provider.</summary>
internal sealed record CompanyIdentity(string Issuer, string Subject, string? Email);

/// <summary>
/// The OpenID Connect provider of the company, such as Microsoft Entra ID or Google: the code flow with PKCE. Its address and
/// keys stay in memory, because every instance can fetch them again.
/// </summary>
internal sealed class CompanyIdentityProvider
{
    public const string HttpClientName = "company-sign-in";
    public const string CallbackPath = "/api/auth/company/callback";
    private static readonly string[] Algorithms =
        [SecurityAlgorithms.RsaSha256, SecurityAlgorithms.RsaSsaPssSha256, SecurityAlgorithms.EcdsaSha256];

    private readonly IHttpClientFactory httpClients;
    private readonly ILogger<CompanyIdentityProvider> logger;
    private readonly ConfigurationManager<OpenIdConnectConfiguration>? provider;
    private readonly string clientId;
    private readonly string clientSecret;
    private readonly string redirectUri;

    public CompanyIdentityProvider(
        IConfiguration configuration,
        IHostEnvironment environment,
        IHttpClientFactory httpClients,
        ILogger<CompanyIdentityProvider> logger)
    {
        this.httpClients = httpClients;
        this.logger = logger;
        clientId = configuration["OIDC_CLIENT_ID"] ?? "";
        clientSecret = configuration["OIDC_CLIENT_SECRET"] ?? "";
        redirectUri = $"{configuration["APP_BASE_URL"]?.TrimEnd('/')}{CallbackPath}";
        Name = configuration["OIDC_NAME"] is { Length: > 0 } name ? name : "company account";
        if (configuration["OIDC_AUTHORITY"] is { Length: > 0 } authority
            && configuration["APP_BASE_URL"] is { Length: > 0 }
            && clientId.Length > 0
            && clientSecret.Length > 0)
        {
            provider = new ConfigurationManager<OpenIdConnectConfiguration>(
                $"{authority.TrimEnd('/')}/.well-known/openid-configuration",
                new OpenIdConnectConfigurationRetriever(),
                new HttpDocumentRetriever(httpClients.CreateClient(HttpClientName)) { RequireHttps = !environment.IsLocal() });
        }
    }

    public string Name { get; }

    public bool IsEnabled => provider is not null;

    /// <summary>Where the user signs in, or null when the provider does not answer.</summary>
    public async Task<string?> CreateUrlAsync(string state, string nonce, string verifier, CancellationToken cancellationToken)
    {
        OpenIdConnectConfiguration configuration;
        try
        {
            configuration = await provider!.GetConfigurationAsync(cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            logger.LogError(ex, "The provider of the company sign-in does not answer. Check OIDC_AUTHORITY.");
            return null;
        }

        var challenge = Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var query = new QueryBuilder
        {
            { "client_id", clientId },
            { "response_type", "code" },
            { "response_mode", "query" },
            { "scope", "openid email profile" },
            { "redirect_uri", redirectUri },
            { "state", state },
            { "nonce", nonce },
            { "code_challenge", challenge },
            { "code_challenge_method", "S256" },
            // Otherwise a browser with one account signs in without asking, on a shared computer as somebody else
            { "prompt", "select_account" }
        };
        return $"{configuration.AuthorizationEndpoint}{query}";
    }

    /// <summary>Exchanges the code for a token and checks it. Returns null when anything about it is wrong.</summary>
    public async Task<CompanyIdentity?> RedeemAsync(string code, string nonce, string verifier, CancellationToken cancellationToken)
    {
        try
        {
            var configuration = await provider!.GetConfigurationAsync(cancellationToken);
            using var client = httpClients.CreateClient(HttpClientName);
            using var response = await client.PostAsync(
                configuration.TokenEndpoint,
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "authorization_code",
                    ["code"] = code,
                    ["redirect_uri"] = redirectUri,
                    ["client_id"] = clientId,
                    ["client_secret"] = clientSecret,
                    ["code_verifier"] = verifier
                }),
                cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("The company sign-in was refused with status {Status}.", (int)response.StatusCode);
                return null;
            }

            using var answer = await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            return answer.RootElement.TryGetProperty("id_token", out var idToken) && idToken.GetString() is { } token
                ? await CheckAsync(token, nonce, cancellationToken)
                : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException
                                   || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            logger.LogError(ex, "The company sign-in failed.");
            return null;
        }
    }

    private async Task<CompanyIdentity?> CheckAsync(string token, string nonce, CancellationToken cancellationToken)
    {
        var result = await ValidateAsync(token, cancellationToken);
        if (result.Exception is SecurityTokenSignatureKeyNotFoundException)
        {
            // The provider changes its keys from time to time
            provider!.RequestRefresh();
            result = await ValidateAsync(token, cancellationToken);
        }

        if (!result.IsValid || result.SecurityToken is not JsonWebToken checkedToken)
        {
            logger.LogWarning("The token of the company sign-in is not valid: {Error}", result.Exception?.GetType().Name);
            return null;
        }

        if (!checkedToken.TryGetPayloadValue<string>("nonce", out var sent)
            || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(sent), Encoding.UTF8.GetBytes(nonce))
            || string.IsNullOrEmpty(checkedToken.Subject))
        {
            logger.LogWarning("The token of the company sign-in is for another sign-in.");
            return null;
        }

        return new CompanyIdentity(
            checkedToken.Issuer,
            checkedToken.Subject,
            checkedToken.TryGetPayloadValue<string>("email", out var email) ? email : null);
    }

    private async Task<TokenValidationResult> ValidateAsync(string token, CancellationToken cancellationToken)
    {
        var configuration = await provider!.GetConfigurationAsync(cancellationToken);
        return await new JsonWebTokenHandler().ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = configuration.Issuer,
            ValidAudience = clientId,
            IssuerSigningKeys = configuration.SigningKeys,
            ValidAlgorithms = Algorithms
        });
    }
}
