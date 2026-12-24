using LeaveManagement.Shared.Data;
using Microsoft.AspNetCore.Authentication.JwtBearer;

namespace LeaveManagement.Notifications;

/// <summary>Tells employees about decisions. It learns about them only through leave events.</summary>
public static class NotificationsModule
{
    private const string HubPath = "/hubs/notifications";

    public static IServiceCollection AddNotificationsModule(this IServiceCollection services)
    {
        services.AddSingleton<IModuleModel, NotificationsModel>();
        services.AddSingleton<NotificationMetrics>();
        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<NotificationService>();
        services.AddSingleton<LeaveEventConsumer>();
        services.AddHostedService(provider => provider.GetRequiredService<LeaveEventConsumer>());
        services.AddSignalR();

        // Browsers cannot send a header when they open a WebSocket, so the hub also takes the token from the query
        services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
            options.Events = new JwtBearerEvents
            {
                OnMessageReceived = context =>
                {
                    var accessToken = context.Request.Query["access_token"];

                    if (!string.IsNullOrEmpty(accessToken) && context.HttpContext.Request.Path.StartsWithSegments(HubPath))
                    {
                        context.Token = accessToken;
                    }

                    return Task.CompletedTask;
                }
            });
        return services;
    }

    public static void MapNotificationsModule(this IEndpointRouteBuilder app)
    {
        app.MapHub<NotificationHub>(HubPath);
        app.MapNotificationEndpoints();
    }
}
