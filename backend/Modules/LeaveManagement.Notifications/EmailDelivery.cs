namespace LeaveManagement.Notifications;

/// <summary>
/// For an email that somebody waits for on the screen. Tries a few times, because a mail server is often only away for a
/// moment. All others go through <see cref="OutgoingMessages"/>.
/// </summary>
internal static class EmailDelivery
{
    private static readonly TimeSpan[] RetryDelays = [TimeSpan.FromMilliseconds(250), TimeSpan.FromSeconds(1)];

    /// <param name="sender">The mail server.</param>
    /// <param name="address">Who gets the email.</param>
    /// <param name="email">Subject and text.</param>
    /// <param name="purpose">What the log calls it. Must not contain anything secret.</param>
    /// <param name="metrics">Counts the failure.</param>
    /// <param name="logger">Gets each failed attempt.</param>
    /// <param name="cancellationToken">Ends the attempts.</param>
    public static async Task<bool> TrySendAsync(
        this INotificationEmailSender sender,
        string address,
        (string Subject, string PlainText, string Html) email,
        string purpose,
        NotificationMetrics metrics,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await sender.SendAsync(address, email.Subject, email.PlainText, email.Html, cancellationToken);
                return true;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                if (attempt == RetryDelays.Length)
                {
                    logger.LogError(ex, "Email for {Purpose} failed after {Attempts} attempts.", purpose, attempt + 1);
                    metrics.EmailFailed();
                    return false;
                }

                logger.LogWarning(
                    "Email for {Purpose} failed on attempt {Attempt}: {Error}. Retrying...", purpose, attempt + 1, ex.Message);
                await Task.Delay(RetryDelays[attempt], cancellationToken);
            }
        }
    }
}
