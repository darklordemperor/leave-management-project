using System.Security.Claims;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Identity;

internal static class CompanySignInEndpoints
{
    private const string CookieName = "companySignIn";
    private const string CookiePath = "/api/auth/company";

    public static void MapCompanySignInEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth/company");

        group.MapGet("/", (CompanySignInService service) => ApiResults.Ok(service.GetSettings()))
        .WithSummary("Get company sign-in")
        .WithDescription("Whether people can sign in with an account of the company, such as Microsoft or Google, and what it is called.");

        group.MapPost("/start", async (
            CompanySignInService service,
            IConfiguration configuration,
            IHostEnvironment environment,
            HttpResponse response,
            CancellationToken cancellationToken) =>
            ToStartResult(
                await service.StartAsync(userId: null, cancellationToken),
                response,
                AuthEndpoints.IsCookieSecure(configuration, environment)))
        .WithSummary("Start the company sign-in")
        .WithDescription("Returns the address of the provider, to which the browser goes next, and sets a cookie for the way back. Returns 503 COMPANY_SIGN_IN_UNAVAILABLE when it is not set up or the provider does not answer.");

        group.MapGet("/callback", async (
            string? code,
            string? state,
            CompanySignInService service,
            IConfiguration configuration,
            IHostEnvironment environment,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            httpContext.Request.Cookies.TryGetValue(CookieName, out var cookie);
            httpContext.Response.Cookies.Delete(CookieName, new CookieOptions { Path = CookiePath });
            var outcome = await service.FinishAsync(cookie, state, code, ClientInfo.Of(httpContext), cancellationToken);
            if (outcome.Tokens is { } tokens)
            {
                AuthEndpoints.AppendRefreshTokenCookie(
                    httpContext.Response, tokens.RefreshToken, tokens.RefreshTokenExpiresAt,
                    AuthEndpoints.IsCookieSecure(configuration, environment));
                return Results.LocalRedirect("/dashboard");
            }

            return Results.LocalRedirect(outcome.WasLinking
                ? $"/dashboard?company={outcome.Problem ?? "LINKED"}"
                : $"/auth/login?company={outcome.Problem}");
        })
        .WithSummary("Come back from the provider")
        .WithDescription("The provider sends the browser here. Signs in the user who connected this company account, or connects it, and goes on to a page of the app. Problems are in the query as company, such as COMPANY_ACCOUNT_NOT_LINKED.");

        group.MapGet("/link", async (
            ClaimsPrincipal user,
            CompanySignInService service,
            CancellationToken cancellationToken) =>
            ApiResults.Ok(await service.FindAsync(user.GetUserId(), cancellationToken)))
        .RequireAuthorization()
        .WithSummary("Get the own company account")
        .WithDescription("Returns the company account that the signed-in user connected, or null.");

        group.MapPost("/link", async (
            LinkCompanyAccountRequest request,
            ClaimsPrincipal user,
            CompanySignInService service,
            IPasswordVerifier passwords,
            IConfiguration configuration,
            IHostEnvironment environment,
            HttpResponse response,
            CancellationToken cancellationToken) =>
            await passwords.VerifyPasswordAsync(user.GetUserId(), request.CurrentPassword, cancellationToken)
                ? ToStartResult(
                    await service.StartAsync(user.GetUserId(), cancellationToken),
                    response,
                    AuthEndpoints.IsCookieSecure(configuration, environment))
                : ApiResults.BadRequest("Current password is incorrect.", "WRONG_PASSWORD"))
        .RequireAuthorization()
        .WithSummary("Connect a company account")
        .WithDescription("Needs the current password, and returns the address of the provider like the sign-in. Replaces an account that was connected before.");

        group.MapDelete("/link", async (
            ClaimsPrincipal user,
            CompanySignInService service,
            CancellationToken cancellationToken) =>
            await service.UnlinkAsync(user.GetUserId(), cancellationToken)
                ? ApiResults.NoData("Company account disconnected")
                : ApiResults.NotFound())
        .RequireAuthorization()
        .WithSummary("Disconnect the company account")
        .WithDescription("After that only the password signs in.");
    }

    private static IResult ToStartResult((string Url, string Cookie)? start, HttpResponse response, bool secure)
    {
        if (start is not var (url, cookie))
        {
            return Results.Json(
                new ApiResponse<object?>(
                    false, null, "The company sign-in is not available. Use your password.", "COMPANY_SIGN_IN_UNAVAILABLE"),
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        response.Cookies.Append(CookieName, cookie, new CookieOptions
        {
            HttpOnly = true,
            Secure = secure,
            // The provider sends the browser back from another site, where a strict cookie would be missing
            SameSite = SameSiteMode.Lax,
            Path = CookiePath,
            MaxAge = CompanySignInService.ValidFor
        });
        return ApiResults.Ok(new CompanySignInStartResponse(url));
    }
}
