namespace LeaveManagement.Identity;

/// <summary>Once a day deletes what nobody can use any more. Several instances may do it at the same time.</summary>
internal sealed class IdentityCleanupService(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<IdentityCleanupService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromDays(1);

    /// <summary>Addresses and times of sign-ins are personal data, so they do not stay forever.</summary>
    private const int DefaultRetentionDays = 365;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);

        do
        {
            await CleanUpAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task CleanUpAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var repository = scope.ServiceProvider.GetRequiredService<IAuthRepository>();
            var now = DateTime.UtcNow;

            var tokens = await repository.DeleteExpiredTokensAsync(now, cancellationToken);
            var retentionDays = int.TryParse(configuration["LOGIN_HISTORY_RETENTION_DAYS"], out var days)
                ? days
                : DefaultRetentionDays;
            var attempts = retentionDays > 0
                ? await repository.DeleteLoginAttemptsBeforeAsync(now.AddDays(-retentionDays), cancellationToken)
                : 0;

            logger.LogInformation("Deleted {Tokens} expired tokens and {Attempts} old login attempts.", tokens, attempts);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to delete expired tokens and old login attempts.");
        }
    }
}
