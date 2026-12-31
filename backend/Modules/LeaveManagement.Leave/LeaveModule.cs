using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Shared.Data;

namespace LeaveManagement.Leave;

/// <summary>Leave requests, the balances and profiles of the staff, and the log of what happened.</summary>
public static class LeaveModule
{
    public static IServiceCollection AddLeaveModule(this IServiceCollection services)
    {
        services.AddSingleton<IModuleModel, LeaveModel>();
        services.AddSingleton<LeaveMetrics>();
        services.AddScoped<ILeaveRequestRepository, LeaveRequestRepository>();
        services.AddScoped<IStaffDirectory, StaffRepository>();
        services.AddScoped<INewUserHandler, StaffRepository>();
        services.AddScoped<ITeamRepository, TeamRepository>();
        services.AddScoped<LeaveRequestService>();
        services.AddScoped<TeamService>();
        services.AddScoped<LeavePhase3Service>();
        services.AddHostedService<LeaveRequestExpiryService>();
        services.AddHostedService<LeaveRequestReminderService>();
        return services;
    }

    public static void MapLeaveModule(this IEndpointRouteBuilder app)
    {
        app.MapLeaveRequestEndpoints();
        app.MapTeamEndpoints();
        app.MapPublicHolidayEndpoints();
        app.MapLeavePhase3Endpoints();
    }
}
