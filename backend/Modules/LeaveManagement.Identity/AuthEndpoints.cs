using System.Security.Claims;
using System.Text.Json;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Identity;

internal static class AuthEndpoints
{
    private const string RefreshTokenCookieName = "refreshToken";

    public static RouteGroupBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth");

        group.MapPost("/register", async (
            RegisterRequest request,
            AuthService authService,
            IConfiguration configuration,
            IHostEnvironment environment,
            HttpResponse response,
            CancellationToken cancellationToken) =>
        {
            var result = await authService.RegisterAsync(request, cancellationToken);
            AppendRefreshTokenCookie(response, result.RefreshToken, result.RefreshTokenExpiresAt, IsCookieSecure(configuration, environment));
            return ApiResults.Ok(result.ToResponse());
        })
        .WithSummary("Register a manager or employee")
        .WithDescription("Creates a user with a manager or employee profile, hashes the password with BCrypt, and returns JWT access and refresh tokens.");

        group.MapPost("/login", async (
            LoginRequest request,
            AuthService authService,
            IConfiguration configuration,
            IHostEnvironment environment,
            HttpContext httpContext,
            HttpResponse response,
            CancellationToken cancellationToken) =>
        {
            var ip = httpContext.Connection.RemoteIpAddress?.ToString();
            var (result, isLocked, isDeactivated) = await authService.LoginAsync(request, ip, cancellationToken);

            if (isDeactivated)
            {
                return Results.Json(
                    new ApiResponse<object?>(false, null, "This account has been deactivated.", "ACCOUNT_DEACTIVATED"),
                    statusCode: StatusCodes.Status403Forbidden);
            }

            if (isLocked)
            {
                return Results.Json(
                    new ApiResponse<object?>(false, null, "Account temporarily locked due to too many failed login attempts.", "ACCOUNT_LOCKED"),
                    statusCode: StatusCodes.Status429TooManyRequests);
            }

            if (result is null)
            {
                return ApiResults.Unauthorized("Invalid username or password", "INVALID_CREDENTIALS");
            }

            AppendRefreshTokenCookie(response, result.RefreshToken, result.RefreshTokenExpiresAt, IsCookieSecure(configuration, environment));
            return ApiResults.Ok(result.ToResponse());
        })
        .WithSummary("Log in")
        .WithDescription("Validates credentials, returns a JWT access token, and writes the refresh token to an HttpOnly cookie and response body.");

        group.MapPost("/refresh", async (
            HttpRequest request,
            AuthService authService,
            IConfiguration configuration,
            IHostEnvironment environment,
            HttpResponse response,
            CancellationToken cancellationToken) =>
        {
            var refreshToken = await ReadRefreshTokenAsync(request, cancellationToken);

            if (string.IsNullOrWhiteSpace(refreshToken))
            {
                return ApiResults.Unauthorized("Refresh token is required", "REFRESH_TOKEN_REQUIRED");
            }

            var result = await authService.RefreshAsync(refreshToken, cancellationToken);

            if (result is null)
            {
                return ApiResults.Unauthorized("Refresh token is invalid or expired", "INVALID_REFRESH_TOKEN");
            }

            AppendRefreshTokenCookie(response, result.RefreshToken, result.RefreshTokenExpiresAt, IsCookieSecure(configuration, environment));
            return ApiResults.Ok(result.ToResponse());
        })
        .WithSummary("Refresh tokens")
        .WithDescription("Reads a refresh token from the HttpOnly cookie or request body, rotates it, and returns a new token pair.");

        group.MapPost("/logout", async (
            HttpRequest request,
            AuthService authService,
            HttpResponse response,
            CancellationToken cancellationToken) =>
        {
            var refreshToken = await ReadRefreshTokenAsync(request, cancellationToken);

            if (string.IsNullOrWhiteSpace(refreshToken))
            {
                return ApiResults.NoData("Logged out");
            }

            await authService.LogoutAsync(refreshToken, cancellationToken);
            response.Cookies.Delete(RefreshTokenCookieName);
            return ApiResults.NoData("Logged out");
        })
        .WithSummary("Log out")
        .WithDescription("Revokes the current refresh token and clears the refresh-token cookie.");

        group.MapPost("/logout-all", async (
            ClaimsPrincipal user,
            AuthService authService,
            HttpResponse response,
            CancellationToken cancellationToken) =>
        {
            await authService.LogoutAllAsync(user.GetUserId(), cancellationToken);
            response.Cookies.Delete(RefreshTokenCookieName);
            return ApiResults.NoData("Logged out from all devices");
        })
        .RequireAuthorization()
        .WithSummary("Log out all devices")
        .WithDescription("Revokes every active refresh token for the signed-in user and clears the refresh-token cookie.");

        group.MapPost("/change-password", async (
            ChangePasswordRequest request,
            ClaimsPrincipal user,
            AuthService authService,
            HttpResponse response,
            CancellationToken cancellationToken) =>
        {
            var error = await authService.ChangePasswordAsync(user.GetUserId(), request, cancellationToken);
            if (error is not null)
            {
                return ApiResults.BadRequest(error, "PASSWORD_CHANGE_FAILED");
            }

            response.Cookies.Delete(RefreshTokenCookieName);
            return ApiResults.NoData("Password changed");
        })
        .RequireAuthorization()
        .WithSummary("Change password")
        .WithDescription("Verifies the current password, updates the password hash, and revokes all active refresh tokens.");

        return group;
    }

    private static bool IsCookieSecure(IConfiguration configuration, IHostEnvironment environment)
    {
        if (bool.TryParse(configuration["COOKIE_SECURE"], out var configured))
        {
            return configured;
        }

        return !environment.IsDevelopment()
            && !environment.IsEnvironment("Testing")
            && !environment.IsEnvironment("Docker");
    }

    private static void AppendRefreshTokenCookie(HttpResponse response, string refreshToken, DateTime expiresAt, bool secure)
    {
        response.Cookies.Append(RefreshTokenCookieName, refreshToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = secure,
            SameSite = SameSiteMode.Strict,
            Expires = expiresAt
        });
    }

    private static async Task<string?> ReadRefreshTokenAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (request.Cookies.TryGetValue(RefreshTokenCookieName, out var cookieToken)
            && !string.IsNullOrWhiteSpace(cookieToken))
        {
            return cookieToken;
        }

        if (request.ContentLength is null or 0)
        {
            return null;
        }

        var body = await JsonSerializer.DeserializeAsync<RefreshRequest>(
            request.Body,
            new JsonSerializerOptions(JsonSerializerDefaults.Web),
            cancellationToken);

        return body?.RefreshToken;
    }
}
