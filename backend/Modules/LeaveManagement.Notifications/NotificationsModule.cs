using LeaveManagement.Identity.Contracts;
using LeaveManagement.Shared.Data;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using StackExchange.Redis;

namespace LeaveManagement.Notifications;

/// <summary>Tells employees about decisions. It learns about them only through leave events.</summary>
public static class NotificationsModule
{
    private const string HubPath = "/hubs/notifications";

    public static IServiceCollection AddNotificationsModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IModuleModel, NotificationsModel>();
        services.AddSingleton<NotificationMetrics>();
        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddSingleton<INotificationEmailSender, SmtpNotificationEmailSender>();
        services.AddScoped<IPasswordResetSender, PasswordResetEmailSender>();
        services.AddScoped<IOutgoingMessageRepository, OutgoingMessageRepository>();
        services.AddScoped<OutgoingMessages>();
        services.AddSingleton<OutgoingMessageSender>();
        services.AddHostedService(provider => provider.GetRequiredService<OutgoingMessageSender>());
        services.AddScoped<IPushSubscriptionRepository, PushSubscriptionRepository>();
        services.AddScoped<PushService>();
        services.AddSingleton<PushKeys>();
        services.AddSingleton<PushClient>();
        services.AddHttpClient(PushClient.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(15))
            // Only the services of the browsers may be called, and not where they might send us
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false })
            .RemoveAllLoggers();
        services.AddSingleton<SummaryEmailService>();
        services.AddHostedService(provider => provider.GetRequiredService<SummaryEmailService>());
        services.AddScoped<NotificationService>();
        services.AddScoped<LeaveEventHandler>();
        services.AddScoped<IDeadLetterRepository, DeadLetterRepository>();
        services.AddScoped<DeadLetterService>();
        services.AddScoped<IWebhookRepository, WebhookRepository>();
        services.AddScoped<WebhookService>();
        services.AddSingleton<WebhookAddresses>();
        services.AddSingleton<WebhookClient>();
        services.AddHttpClient(WebhookClient.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(10))
            .ConfigurePrimaryHttpMessageHandler(provider => new SocketsHttpHandler
            {
                ConnectCallback = provider.GetRequiredService<WebhookAddresses>().ConnectAsync,
                // Both would lead around the check of the address
                AllowAutoRedirect = false,
                UseProxy = false
            })
            // The address can contain a key of the other system
            .RemoveAllLoggers();
        services.AddSingleton<WebhookSender>();
        services.AddHostedService(provider => provider.GetRequiredService<WebhookSender>());
        services.AddScoped<EmailConfirmationService>();
        services.AddSingleton<LeaveEventConsumer>();
        services.AddHostedService(provider => provider.GetRequiredService<LeaveEventConsumer>());
        services.AddHostedService<NotificationCleanupService>();
        var signalR = services.AddSignalR();
        if (configuration["REDIS_CONNECTION"] is { Length: > 0 } redis)
        {
            // Every instance only knows its own browsers, so they pass notifications on to each other
            signalR.AddStackExchangeRedis(redis, options =>
            {
                options.Configuration.ChannelPrefix = RedisChannel.Literal("leave-management");
                options.Configuration.AbortOnConnectFail = false;
                // While Redis is away nobody waits for it: the notification is in the database
                options.Configuration.BacklogPolicy = BacklogPolicy.FailFast;
            });
        }

        // Browsers cannot send a header when they open a WebSocket, so the hub also takes the token from the query
        services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
        {
            // Adds to the events, because Identity has its own there
            options.Events ??= new JwtBearerEvents();
            options.Events.OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];

                if (!string.IsNullOrEmpty(accessToken) && context.HttpContext.Request.Path.StartsWithSegments(HubPath))
                {
                    context.Token = accessToken;
                }

                return Task.CompletedTask;
            };
        });
        return services;
    }

    public static void MapNotificationsModule(this IEndpointRouteBuilder app)
    {
        app.MapHub<NotificationHub>(HubPath).RequireAuthorization();
        app.MapNotificationEndpoints();
        app.MapPushEndpoints();
        app.MapDeadLetterEndpoints();
        app.MapWebhookEndpoints();
    }
}
