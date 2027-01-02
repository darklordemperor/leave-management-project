using LeaveManagement.Identity.Contracts;
using LeaveManagement.Shared.Api;
using LeaveManagement.Shared.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

namespace LeaveManagement.Identity;

/// <summary>Users, their passwords, and their tokens.</summary>
public static class IdentityModule
{
    public static IServiceCollection AddIdentityModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IModuleModel, IdentityModel>();
        services.AddScoped<IAuthRepository, AuthRepository>();
        services.AddScoped<IUserDirectory, UserDirectory>();
        services.AddScoped<AuthService>();
        services.AddScoped<IInvitationService>(sp => sp.GetRequiredService<AuthService>());
        services.AddScoped<IPasswordAdminService>(sp => sp.GetRequiredService<AuthService>());
        services.AddScoped<ILoginAuditService>(sp => sp.GetRequiredService<AuthService>());
        services.AddScoped<IUserAccountAdminService>(sp => sp.GetRequiredService<AuthService>());
        services.AddScoped<IPasswordVerifier>(sp => sp.GetRequiredService<AuthService>());
        services.AddScoped<IApiKeyRepository, ApiKeyRepository>();
        services.AddScoped<ApiKeyService>();
        services.AddScoped<IApiKeyService>(sp => sp.GetRequiredService<ApiKeyService>());
        services.AddScoped<TwoFactorService>();
        services.AddHttpClient(CompanyIdentityProvider.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(10));
        services.AddSingleton<CompanyIdentityProvider>();
        services.AddScoped<CompanySignInService>();
        services.AddScoped<PasswordResetService>();
        services.AddSingleton<PasswordResetWorker>();
        services.AddHostedService(sp => sp.GetRequiredService<PasswordResetWorker>());
        services.AddSingleton<IdentityCleanupService>();
        services.AddHostedService(sp => sp.GetRequiredService<IdentityCleanupService>());
        services.AddSingleton<TokenService>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateIssuerSigningKey = true,
                    ValidateLifetime = true,
                    ValidIssuer = configuration["JWT_ISSUER"] ?? "LeaveManagementAPI",
                    ValidAudience = configuration["JWT_AUDIENCE"] ?? "LeaveManagementClient",
                    IssuerSigningKeys = TokenService.AcceptedKeys(configuration),
                    NameClaimType = "username",
                    RoleClaimType = "role"
                };
                // A token is valid until it expires, but who is deactivated, got another role, or ended the session is out
                // at once. Asks the database every time, because another instance may have changed it
                options.Events ??= new JwtBearerEvents();
                options.Events.OnTokenValidated = async context =>
                {
                    var repository = context.HttpContext.RequestServices.GetRequiredService<IAuthRepository>();
                    var user = context.Principal!;
                    if (!await repository.IsSignedInAsync(
                            user.GetUserId(), user.GetRole(), user.GetSessionId(), context.HttpContext.RequestAborted))
                    {
                        context.Fail("The account is deactivated, or the token is no longer true.");
                    }
                };
            });
        services.AddAuthentication()
            .AddScheme<AuthenticationSchemeOptions, ApiKeyHandler>(ApiKeyAuthentication.Policy, configureOptions: null);
        services.AddAuthorizationBuilder()
            .AddPolicy(ApiKeyAuthentication.Policy, policy => policy
                .AddAuthenticationSchemes(ApiKeyAuthentication.Policy)
                .RequireAuthenticatedUser());
        return services;
    }

    public static void MapIdentityModule(this IEndpointRouteBuilder app)
    {
        app.MapAuthEndpoints();
        app.MapTwoFactorEndpoints();
        app.MapCompanySignInEndpoints();
    }
}
