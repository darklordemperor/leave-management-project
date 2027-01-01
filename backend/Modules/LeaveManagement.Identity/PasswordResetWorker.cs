using System.Threading.Channels;

namespace LeaveManagement.Identity;

/// <summary>
/// Sends password reset links after the response, so neither the answer nor its time tells whether a user exists. What
/// waits here is lost when the instance stops, and then the user asks again.
/// </summary>
internal sealed class PasswordResetWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<PasswordResetWorker> logger) : BackgroundService
{
    private readonly Channel<string> usernames = Channel.CreateBounded<string>(
        new BoundedChannelOptions(1000) { FullMode = BoundedChannelFullMode.DropWrite });

    public void Enqueue(string username) => usernames.Writer.TryWrite(username);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var username in usernames.Reader.ReadAllAsync(stoppingToken))
        {
            await SendAsync(username, stoppingToken);
        }
    }

    /// <summary>Sends what waits now, and returns. For tests, where nothing runs in the background.</summary>
    public async Task SendWaitingAsync(CancellationToken cancellationToken)
    {
        while (usernames.Reader.TryRead(out var username))
        {
            await SendAsync(username, cancellationToken);
        }
    }

    private async Task SendAsync(string username, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<PasswordResetService>().SendLinkAsync(username, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "A password reset link could not be prepared.");
        }
    }
}
