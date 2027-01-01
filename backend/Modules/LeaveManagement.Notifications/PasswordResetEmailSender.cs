using LeaveManagement.Identity.Contracts;

namespace LeaveManagement.Notifications;

/// <summary>
/// Sends the link to the confirmed address in the account settings, also when notification emails are off. The address of the app
/// comes from the configuration and never from the request, where somebody could put their own.
/// </summary>
internal sealed class PasswordResetEmailSender(
    INotificationRepository repository,
    INotificationEmailSender emailSender,
    IConfiguration configuration,
    NotificationMetrics metrics,
    ILogger<PasswordResetEmailSender> logger) : IPasswordResetSender
{
    public async Task<bool> SendAsync(Guid userId, string token, TimeSpan validFor, CancellationToken cancellationToken)
    {
        if (configuration["APP_BASE_URL"] is not { Length: > 0 } baseUrl
            || string.IsNullOrWhiteSpace(configuration["SMTP_HOST"]))
        {
            logger.LogWarning("Password reset links need APP_BASE_URL and SMTP_HOST.");
            return false;
        }

        var preference = await repository.GetPreferenceAsync(userId, cancellationToken);
        if (preference is not { EmailAddress: { Length: > 0 } address, EmailConfirmedAt: not null })
        {
            return false;
        }

        // After the #, so browsers send it to no server and no log gets it
        var link = $"{baseUrl.TrimEnd('/')}/auth/reset-password#token={token}";
        return await emailSender.TrySendAsync(
            address,
            NotificationEmailTemplates.RenderPasswordReset(link, (int)validFor.TotalMinutes, preference.Language),
            $"password reset of user {userId}",
            metrics,
            logger,
            cancellationToken);
    }
}
