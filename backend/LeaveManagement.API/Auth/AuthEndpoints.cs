using System.Text.Json;
using LeaveManagement.API.Auth.Contracts;

namespace LeaveManagement.API.Auth;

public static class AuthEndpoints
{
    private const string RefreshTokenCookieName = "refreshToken";

    public static RouteGroupBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth");

        group.MapPost("/register", async (
            RegisterRequest request,
            AuthService authService,
            HttpResponse response,
            CancellationToken cancellationToken) =>
        {
            var result = await authService.RegisterAsync(request, cancellationToken);
            AppendRefreshTokenCookie(response, result.RefreshToken, result.RefreshTokenExpiresAt);
            return Results.Ok(result.ToResponse());
        });

        group.MapPost("/login", async (
            LoginRequest request,
            AuthService authService,
            HttpResponse response,
            CancellationToken cancellationToken) =>
        {
            var result = await authService.LoginAsync(request, cancellationToken);

            if (result is null)
            {
                return Results.Unauthorized();
            }

            AppendRefreshTokenCookie(response, result.RefreshToken, result.RefreshTokenExpiresAt);
            return Results.Ok(result.ToResponse());
        });

        group.MapPost("/refresh", async (
            HttpRequest request,
            AuthService authService,
            HttpResponse response,
            CancellationToken cancellationToken) =>
        {
            var refreshToken = await ReadRefreshTokenAsync(request, cancellationToken);

            if (string.IsNullOrWhiteSpace(refreshToken))
            {
                return Results.Unauthorized();
            }

            var result = await authService.RefreshAsync(refreshToken, cancellationToken);

            if (result is null)
            {
                return Results.Unauthorized();
            }

            AppendRefreshTokenCookie(response, result.RefreshToken, result.RefreshTokenExpiresAt);
            return Results.Ok(result.ToResponse());
        });

        group.MapPost("/logout", async (
            HttpRequest request,
            AuthService authService,
            HttpResponse response,
            CancellationToken cancellationToken) =>
        {
            var refreshToken = await ReadRefreshTokenAsync(request, cancellationToken);

            if (string.IsNullOrWhiteSpace(refreshToken))
            {
                return Results.NoContent();
            }

            await authService.LogoutAsync(refreshToken, cancellationToken);
            response.Cookies.Delete(RefreshTokenCookieName);
            return Results.NoContent();
        });

        return group;
    }

    private static void AppendRefreshTokenCookie(HttpResponse response, string refreshToken, DateTime expiresAt)
    {
        response.Cookies.Append(RefreshTokenCookieName, refreshToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = false,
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
