using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Shared.Data;
using OpenTelemetry;

namespace LeaveManagement.Notifications;

/// <summary>
/// Writes the summary emails from Monday to Friday, once it is SUMMARY_EMAIL_HOUR (UTC). Weekly ones come on Monday, or on a
/// later day when the API was away. Several instances may do it at the same time: everybody still gets one.
/// </summary>
internal sealed class SummaryEmailService(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<SummaryEmailService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    /// <summary>After that the next one is near.</summary>
    private static readonly TimeSpan KeepFor = TimeSpan.FromHours(12);

    /// <summary>8 o'clock in Thailand.</summary>
    private const int DefaultHour = 1;

    private int Hour => int.TryParse(configuration["SUMMARY_EMAIL_HOUR"], out var hour) && hour is >= 0 and <= 23
        ? hour
        : DefaultHour;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await WriteDueAsync(DateTime.UtcNow, stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Failed to write the summary emails; trying again.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>Returns how many emails it wrote.</summary>
    public async Task<int> WriteDueAsync(DateTime now, CancellationToken cancellationToken)
    {
        if (now.Hour < Hour || now.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
        {
            return 0;
        }

        using var quiet = SuppressInstrumentationScope.Begin();
        var today = DateOnly.FromDateTime(now);
        var monday = today.AddDays(DayOfWeek.Monday - today.DayOfWeek);
        IReadOnlyList<Guid> userIds;
        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            if (!scope.ServiceProvider.GetRequiredService<OutgoingMessages>().CanSendEmail)
            {
                return 0;
            }

            userIds = await scope.ServiceProvider.GetRequiredService<INotificationRepository>()
                .ListDueSummariesAsync(today, monday, cancellationToken);
        }

        var written = 0;
        foreach (var userId in userIds)
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var services = scope.ServiceProvider;
            written += await services.GetRequiredService<ITransactionRunner>()
                .RunAsync(token => WriteAsync(services, userId, now, monday, token), cancellationToken)
                ? 1
                : 0;
        }

        return written;
    }

    /// <summary>Returns false when there is nothing to tell, which also counts as done for this day.</summary>
    private async Task<bool> WriteAsync(
        IServiceProvider services,
        Guid userId,
        DateTime now,
        DateOnly monday,
        CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(now);
        var preference = await services.GetRequiredService<INotificationRepository>()
            .TakeSummaryAsync(userId, today, monday, cancellationToken);
        if (preference is not { EmailAddress: { Length: > 0 } address }
            || await services.GetRequiredService<IUserDirectory>().FindUserAsync(userId, cancellationToken)
                is not { IsActive: true, Role: UserRole.Manager or UserRole.HRAdmin } user)
        {
            return false;
        }

        var weekly = preference.SummaryEmail == Domain.SummaryEmail.Weekly;
        var until = weekly ? monday.AddDays(6) : today;
        var summary = await services.GetRequiredService<ITeamSummary>()
            .GetAsync(userId, user.Role, today, until, cancellationToken);
        if (summary.IsEmpty)
        {
            return false;
        }

        var outgoing = services.GetRequiredService<OutgoingMessages>();
        outgoing.AddEmail(
            address,
            SummaryEmailTemplate.Render(summary, today, until, configuration["APP_BASE_URL"], preference.Language),
            now + KeepFor);
        await outgoing.SaveChangesAsync(cancellationToken);
        return true;
    }
}
