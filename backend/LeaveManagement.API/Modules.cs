using LeaveManagement.Admin;
using LeaveManagement.Identity;
using LeaveManagement.Leave;
using LeaveManagement.Notifications;
using LeaveManagement.Shared;

namespace LeaveManagement.API;

/// <summary>The only place that knows all modules.</summary>
public static class Modules
{
    public static IServiceCollection AddModules(this IServiceCollection services, IConfiguration configuration)
    {
        return services
            .AddSharedModule()
            .AddIdentityModule(configuration)
            .AddLeaveModule()
            .AddNotificationsModule(configuration)
            .AddAdminModule();
    }

    public static void MapModules(this IEndpointRouteBuilder app)
    {
        app.MapIdentityModule();
        app.MapLeaveModule();
        app.MapNotificationsModule();
        app.MapAdminModule();
    }
}
