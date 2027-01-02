using System.Security.Claims;
using System.Text.Encodings.Web;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Shared.Api;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace LeaveManagement.Identity;

/// <summary>
/// Signs in other systems with the key in their header. It is not the default, so a key opens nothing but the endpoints that
/// ask for <see cref="ApiKeyAuthentication.Policy"/>.
/// </summary>
internal sealed class ApiKeyHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    ApiKeyService keys) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (Request.Headers[ApiKeyAuthentication.Header].ToString() is not { Length: > 0 and <= 200 } key)
        {
            return AuthenticateResult.NoResult();
        }

        if (await keys.SignInAsync(key, Context.RequestAborted) is not { } name)
        {
            return AuthenticateResult.Fail("The key is unknown or expired.");
        }

        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, name)], Scheme.Name);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        return ApiResults.Unauthorized("The API key is missing, wrong, or expired", "INVALID_API_KEY").ExecuteAsync(Context);
    }
}
