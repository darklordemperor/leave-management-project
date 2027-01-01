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
            var outcome = await authService.LoginAsync(request, ip, cancellationToken);
            if (outcome.Tokens is not { } tokens)
            {
                return outcome.Status switch
                {
                    LoginStatus.Deactivated => Refused(
                        StatusCodes.Status403Forbidden, "This account has been deactivated.", "ACCOUNT_DEACTIVATED"),
                    LoginStatus.Locked => Refused(
                        StatusCodes.Status429TooManyRequests,
                        "Account temporarily locked due to too many failed login attempts.",
                        "ACCOUNT_LOCKED"),
                    LoginStatus.PasswordChangeRequired => Refused(
                        StatusCodes.Status403Forbidden,
                        outcome.Problem ?? "This account still has its first password. Choose a new one.",
                        "PASSWORD_CHANGE_REQUIRED"),
                    LoginStatus.TwoFactorRequired => ApiResults.Unauthorized(
                        "Enter the code of your authenticator app.", "TWO_FACTOR_REQUIRED"),
                    LoginStatus.TwoFactorInvalid => ApiResults.Unauthorized(
                        "The code is wrong or expired.", "TWO_FACTOR_INVALID"),
                    _ => ApiResults.Unauthorized("Invalid username or password", "INVALID_CREDENTIALS")
                };
            }

            AppendRefreshTokenCookie(response, tokens.RefreshToken, tokens.RefreshTokenExpiresAt, IsCookieSecure(configuration, environment));
            return ApiResults.Ok(tokens.ToResponse());
        })
        .WithSummary("Log in")
        .WithDescription("Validates credentials, returns a JWT access token, and writes the refresh token to an HttpOnly cookie and response body. In production the first HR admin has to send newPassword too, and gets 403 PASSWORD_CHANGE_REQUIRED without it. Users with two-step sign-in get 401 TWO_FACTOR_REQUIRED until they send code too.");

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

            var ip = request.HttpContext.Connection.RemoteIpAddress?.ToString();
            var result = await authService.RefreshAsync(refreshToken, ip, cancellationToken);

            if (result is null)
            {
                return ApiResults.Unauthorized("Refresh token is invalid or expired", "INVALID_REFRESH_TOKEN");
            }

            AppendRefreshTokenCookie(response, result.RefreshToken, result.RefreshTokenExpiresAt, IsCookieSecure(configuration, environment));
            return ApiResults.Ok(result.ToResponse());
        })
        .WithSummary("Refresh tokens")
        .WithDescription("Reads a refresh token from the HttpOnly cookie or request body, rotates it, and returns a new token pair. A token that was rotated more than 30 seconds ago ends the whole session.");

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

        group.MapPost("/forgot-password", (ForgotPasswordRequest request, PasswordResetWorker worker) =>
        {
            if (string.IsNullOrWhiteSpace(request.Username))
            {
                return ApiResults.BadRequest("Username is required.", "USERNAME_REQUIRED");
            }

            worker.Enqueue(request.Username.Trim());
            return ApiResults.NoData("If this account has an email address, a link is on its way.");
        })
        .WithSummary("Ask for a password reset link")
        .WithDescription("Emails a link that works once and for 30 minutes to the address in the account settings. Always gives the same answer, so nobody learns which accounts exist. A user gets at most one link every 2 minutes.");

        group.MapPost("/reset-password", async (
            ResetPasswordRequest request,
            PasswordResetService passwords,
            HttpResponse response,
            CancellationToken cancellationToken) =>
        {
            var error = await passwords.ResetAsync(request.Token?.Trim() ?? string.Empty, request.NewPassword, cancellationToken);
            if (error is not null)
            {
                return ApiResults.BadRequest(
                    error, error == PasswordResetService.InvalidToken ? "INVALID_RESET_TOKEN" : "PASSWORD_CHANGE_FAILED");
            }

            response.Cookies.Delete(RefreshTokenCookieName);
            return ApiResults.NoData("Password changed");
        })
        .WithSummary("Set a new password with a reset link")
        .WithDescription("Uses the token of an emailed link once, ends an account lockout, and revokes all active refresh tokens. Returns 400 INVALID_RESET_TOKEN when the link was used, replaced, or is older than 30 minutes.");

        return group;
    }

    private static bool IsCookieSecure(IConfiguration configuration, IHostEnvironment environment)
    {
        if (bool.TryParse(configuration["COOKIE_SECURE"], out var configured))
        {
            return configured;
        }

        return !environment.IsLocal();
    }

    private static IResult Refused(int statusCode, string message, string code)
    {
        return Results.Json(new ApiResponse<object?>(false, null, message, code), statusCode: statusCode);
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
