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
        services.AddScoped<IUserStatusHandler, StaffStatusHandler>();
        services.AddScoped<IUserRoleHandler, StaffStatusHandler>();
        services.AddScoped<ILeavingService, LeavingService>();
        services.AddScoped<IMaintenanceRepository, MaintenanceRepository>();
        services.AddScoped<ITeamRepository, TeamRepository>();
        services.AddScoped<LeaveRequestService>();
        services.AddScoped<TeamService>();
        services.AddScoped<HolidayService>();
        services.AddSingleton<IAttachmentStorage>(provider =>
        {
            var configuration = provider.GetRequiredService<IConfiguration>();
            return configuration["ATTACHMENTS_S3_BUCKET"] is { Length: > 0 }
                ? new S3AttachmentStorage(configuration)
                : new LocalAttachmentStorage(configuration);
        });
        services.AddScoped<ILeaveAttachmentRepository, LeaveAttachmentRepository>();
        services.AddScoped<LeaveAttachmentService>();
        services.AddScoped<IDelegationRepository, DelegationRepository>();
        services.AddScoped<DelegationService>();
        services.AddScoped<ILeavePolicyRepository, LeavePolicyRepository>();
        services.AddScoped<LeavePolicyService>();
        services.AddScoped<IRetentionPolicy, LeavePolicyService>();
        services.AddScoped<ILeaveTypeRepository, LeaveTypeRepository>();
        services.AddScoped<LeaveTypeService>();
        services.AddScoped<ILeaveBalanceRepository, LeaveBalanceRepository>();
        services.AddScoped<LeaveBalanceService>();
        services.AddScoped<ICalendarFeedRepository, CalendarFeedRepository>();
        services.AddScoped<CalendarFeedService>();
        services.AddScoped<IAnalyticsRepository, AnalyticsRepository>();
        services.AddScoped<AnalyticsService>();
        services.AddScoped<IDepartmentRepository, DepartmentRepository>();
        services.AddScoped<DepartmentService>();
        services.AddScoped<IDepartmentDirectory>(provider => provider.GetRequiredService<DepartmentService>());
        services.AddScoped<IBlockedPeriodRepository, BlockedPeriodRepository>();
        services.AddScoped<BlockedPeriodService>();
        services.AddScoped<ILeaveCommentRepository, LeaveCommentRepository>();
        services.AddScoped<LeaveCommentService>();
        services.AddScoped<IOvertimeRepository, OvertimeRepository>();
        services.AddScoped<OvertimeService>();
        services.AddScoped<IPersonalDataRepository, PersonalDataRepository>();
        services.AddScoped<PersonalDataService>();
        services.AddScoped<ITeamSummary, TeamSummaryRepository>();
        services.AddScoped<IIntegrationRepository, IntegrationRepository>();
        services.AddScoped<ILeaveDraftRepository, LeaveDraftRepository>();
        services.AddScoped<LeaveDraftService>();
        services.AddScoped<IReminderRepository, ReminderRepository>();
        services.AddScoped<IActivityArchiveRepository, ActivityArchiveRepository>();
        services.AddScoped<IActivityRecorder, ActivityArchiveRepository>();
        services.AddScoped<ActivityArchiveService>();
        services.AddHostedService<LeaveRequestExpiryService>();
        services.AddHostedService<LeaveRequestReminderService>();
        services.AddHostedService<LeaveMaintenanceService>();
        return services;
    }

    public static void MapLeaveModule(this IEndpointRouteBuilder app)
    {
        app.MapLeaveRequestEndpoints();
        app.MapLeaveDraftEndpoints();
        app.MapIntegrationEndpoints();
        app.MapTeamEndpoints();
        app.MapPublicHolidayEndpoints();
        app.MapLeaveAttachmentEndpoints();
        app.MapDelegationEndpoints();
        app.MapLeavePolicyEndpoints();
        app.MapLeaveTypeEndpoints();
        app.MapLeaveBalanceEndpoints();
        app.MapCalendarFeedEndpoints();
        app.MapAnalyticsEndpoints();
        app.MapDepartmentEndpoints();
        app.MapBlockedPeriodEndpoints();
        app.MapLeaveCommentEndpoints();
        app.MapOvertimeEndpoints();
        app.MapPersonalDataEndpoints();
        app.MapActivityArchiveEndpoints();
    }
}
