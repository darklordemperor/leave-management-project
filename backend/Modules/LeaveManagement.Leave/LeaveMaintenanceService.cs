using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Data;
using LeaveManagement.Shared.Messaging;

namespace LeaveManagement.Leave;

/// <summary>
/// Does what depends on the date: closes accounts after the last working day, lets carried-over days and time off for overtime expire, deletes
/// old files, and archives the activity log. Several instances may do it at the same time.
/// </summary>
internal sealed class LeaveMaintenanceService(
    IServiceScopeFactory scopeFactory,
    LeaveMetrics metrics,
    ILogger<LeaveMaintenanceService> logger) : BackgroundService
{
    /// <summary>How long before carried-over days expire people are told.</summary>
    public const int ReminderDays = 30;

    private const int BatchSize = 100;
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await RunAsync(DateTime.UtcNow, stoppingToken);
        }
    }

    /// <summary>One part that fails does not stop the others, and runs again an hour later.</summary>
    public async Task RunAsync(DateTime now, CancellationToken cancellationToken)
    {
        await TryAsync("close accounts", scope => CloseAccountsAsync(scope, now, cancellationToken), cancellationToken);
        await TryAsync("expire carried-over days", scope => ExpireDaysAsync(scope, now, cancellationToken), cancellationToken);
        await TryAsync("expire overtime days", scope => ExpireOvertimeAsync(scope, now, cancellationToken), cancellationToken);
        await TryAsync("delete old files", scope => DeleteFilesAsync(scope, now, cancellationToken), cancellationToken);
        await TryAsync("archive the activity log", scope => ArchiveActivityAsync(scope, now, cancellationToken), cancellationToken);
    }

    private async Task TryAsync(string work, Func<IServiceProvider, Task> run, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            await run(scope.ServiceProvider);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            metrics.MaintenanceFailed();
            logger.LogError(ex, "Failed to {Work}.", work);
        }
    }

    private async Task CloseAccountsAsync(IServiceProvider services, DateTime now, CancellationToken cancellationToken)
    {
        var departures = await services.GetRequiredService<IMaintenanceRepository>()
            .ListDeparturesAsync(DateOnly.FromDateTime(now), cancellationToken);
        foreach (var departure in departures)
        {
            // Its own scope, so what one failed to save does not get into the next
            await TryAsync($"close the account of user {departure.UserId}", async scope =>
            {
                await scope.GetRequiredService<IUserAccountAdminService>().CloseAccountAsync(
                    departure.SetByUserId, departure.UserId, departure.ReplacementManagerId, cancellationToken);
                logger.LogInformation("Closed the account of user {UserId} after the last working day.", departure.UserId);
            }, cancellationToken);
        }
    }

    private async Task ExpireDaysAsync(IServiceProvider services, DateTime now, CancellationToken cancellationToken)
    {
        var policy = await services.GetRequiredService<ILeavePolicyRepository>().GetAsync(cancellationToken);
        if (policy.CarryOverExpiry is null)
        {
            return;
        }

        var repository = services.GetRequiredService<IMaintenanceRepository>();
        var today = DateOnly.FromDateTime(now);
        var expiresOn = policy.CarryOverExpiresOn(today.Year);
        if (expiresOn >= today && expiresOn <= today.AddDays(ReminderDays))
        {
            await RemindAsync(services, repository, expiresOn.Value, now, cancellationToken);
        }

        var lastExpiredYear = expiresOn < today ? today.Year : today.Year - 1;
        while (await repository.ListWithCarriedOverDaysAsync(
                   policy.CarryOverExpiresFrom, lastExpiredYear, BatchSize, cancellationToken) is { Count: > 0 } userIds)
        {
            await ChangeAsync(services, userIds, profile =>
            {
                if (profile.CarriedOverDaysLeft > 0 && profile.BalanceYear <= lastExpiredYear)
                {
                    profile.ExpireCarriedOverDays(new BalanceChangeSource(profile.UserId, now));
                }
            }, cancellationToken);
            logger.LogInformation("Carried-over days of {Count} people expired.", userIds.Count);
        }
    }

    private async Task ExpireOvertimeAsync(IServiceProvider services, DateTime now, CancellationToken cancellationToken)
    {
        var repository = services.GetRequiredService<IMaintenanceRepository>();
        var today = DateOnly.FromDateTime(now);
        while (await repository.ListWithExpiredOvertimeAsync(today, BatchSize, cancellationToken) is { Count: > 0 } userIds)
        {
            await ChangeAsync(
                services,
                userIds,
                profile => profile.ExpireCompensatoryDays(today, new BalanceChangeSource(profile.UserId, now)),
                cancellationToken);
            logger.LogInformation("Overtime days of {Count} people expired.", userIds.Count);
        }
    }

    private static async Task RemindAsync(
        IServiceProvider services,
        IMaintenanceRepository repository,
        DateOnly expiresOn,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var users = services.GetRequiredService<IUserDirectory>();
        var outbox = services.GetRequiredService<IOutbox>();
        HashSet<Guid> active =
        [
            .. await users.ListActiveUserIdsAsync(UserRole.Employee, cancellationToken),
            .. await users.ListActiveUserIdsAsync(UserRole.Manager, cancellationToken)
        ];
        while (await repository.ListToRemindAsync(expiresOn.Year, BatchSize, cancellationToken) is { Count: > 0 } userIds)
        {
            await ChangeAsync(services, userIds, profile =>
            {
                // Another instance may have told them while this one waited for the lock
                if (profile.CarryOverReminderYear == expiresOn.Year)
                {
                    return;
                }

                profile.CarryOverReminderYear = expiresOn.Year;
                if (active.Contains(profile.UserId) && profile.CarriedOverDaysLeft > 0)
                {
                    outbox.Add(new LeaveEvent(
                        Guid.CreateVersion7(),
                        LeaveEventType.CarryOverReminder,
                        Guid.Empty,
                        profile.UserId,
                        LeaveType.Annual,
                        expiresOn,
                        expiresOn,
                        0,
                        null,
                        now,
                        CarriedOverDays: profile.CarriedOverDaysLeft));
                }
            }, cancellationToken);
        }
    }

    private static Task ChangeAsync(
        IServiceProvider services,
        IReadOnlyCollection<Guid> userIds,
        Action<EmployeeProfile> change,
        CancellationToken cancellationToken)
    {
        var repository = services.GetRequiredService<ILeaveRequestRepository>();
        return services.GetRequiredService<ITransactionRunner>().RunAsync(async token =>
        {
            foreach (var profile in (await repository.LockEmployeeProfilesAsync(userIds, token)).Values)
            {
                change(profile);
            }

            await repository.SaveChangesAsync(token);
            return true;
        }, cancellationToken);
    }

    private static async Task ArchiveActivityAsync(IServiceProvider services, DateTime now, CancellationToken cancellationToken)
    {
        var policy = await services.GetRequiredService<ILeavePolicyRepository>().GetAsync(cancellationToken);
        if (policy.ActivityLogRetentionMonths > 0)
        {
            await services.GetRequiredService<ActivityArchiveService>()
                .ArchiveAsync(now, policy.ActivityLogRetentionMonths, cancellationToken);
        }
    }

    private async Task DeleteFilesAsync(IServiceProvider services, DateTime now, CancellationToken cancellationToken)
    {
        var policy = await services.GetRequiredService<ILeavePolicyRepository>().GetAsync(cancellationToken);
        if (policy.AttachmentRetentionMonths == 0)
        {
            return;
        }

        var repository = services.GetRequiredService<IMaintenanceRepository>();
        var storage = services.GetRequiredService<IAttachmentStorage>();
        var before = DateOnly.FromDateTime(now).AddMonths(-policy.AttachmentRetentionMonths);
        while (await repository.ListAttachmentsBeforeAsync(before, BatchSize, cancellationToken) is { Count: > 0 } attachments)
        {
            foreach (var attachment in attachments)
            {
                // The file first: when this stops in between, the row is still there to try again
                await storage.DeleteAsync(attachment.StorageKey, cancellationToken);
                await repository.DeleteAttachmentAsync(attachment.Id, cancellationToken);
            }

            logger.LogInformation("Deleted {Count} files of leave before {Day}.", attachments.Count, before);
        }
    }
}
