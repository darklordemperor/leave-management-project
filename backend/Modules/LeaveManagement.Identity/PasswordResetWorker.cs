using OpenTelemetry;

namespace LeaveManagement.Identity;

/// <summary>
/// Prepares password reset links after the response, so neither the answer nor its time tells whether a user exists. The
/// requests wait in the database, so none is lost when an instance stops.
/// </summary>
internal sealed class PasswordResetWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<PasswordResetWorker> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(PollInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await HandleWaitingAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "A password reset link could not be prepared; trying again.");
            }
        }
    }

    /// <summary>Handles what waits now, and returns.</summary>
    public async Task HandleWaitingAsync(CancellationToken cancellationToken)
    {
        // Looking every few seconds would fill the traces with nothing
        using var quiet = SuppressInstrumentationScope.Begin();
        bool found;
        do
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            found = await scope.ServiceProvider.GetRequiredService<PasswordResetService>()
                .HandleNextRequestAsync(cancellationToken);
        }
        while (found);
    }
}
