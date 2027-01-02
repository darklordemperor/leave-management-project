namespace LeaveManagement.Admin;

/// <summary>Overviews for HR. It has no data of its own and combines what the other modules tell.</summary>
public static class AdminModule
{
    public static IServiceCollection AddAdminModule(this IServiceCollection services)
    {
        services.AddScoped<AdminService>();
        return services;
    }

    public static void MapAdminModule(this IEndpointRouteBuilder app)
    {
        app.MapAdminEndpoints();
        app.MapApiKeyEndpoints();
    }
}
