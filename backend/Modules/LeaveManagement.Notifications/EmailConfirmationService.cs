using System.Security.Cryptography;
using System.Text;

namespace LeaveManagement.Notifications;

/// <summary>
/// Checks that the address in the account settings belongs to the user, before password reset links go there. It is a code
/// and not a link, because whoever gets an email by mistake has no session to enter the code in.
/// </summary>
internal sealed class EmailConfirmationService(
    INotificationRepository repository,
    INotificationEmailSender emailSender,
    IConfiguration configuration,
    NotificationMetrics metrics,
    ILogger<EmailConfirmationService> logger)
{
    public const int MaxAttempts = 5;
    public static readonly TimeSpan ValidFor = TimeSpan.FromMinutes(30);

    /// <summary>So nobody can fill the mailbox of somebody else.</summary>
    public static readonly TimeSpan MinInterval = TimeSpan.FromMinutes(1);

    /// <summary>Returns why there is no email, or null.</summary>
    public async Task<(string Message, string Code)?> SendCodeAsync(Guid userId, CancellationToken cancellationToken)
    {
        var preference = await repository.GetPreferenceAsync(userId, cancellationToken);
        if (preference is not { EmailAddress: { Length: > 0 } address, EmailConfirmedAt: null })
        {
            return ("There is no email address to confirm.", "NO_EMAIL_TO_CONFIRM");
        }

        if (string.IsNullOrWhiteSpace(configuration["SMTP_HOST"]))
        {
            logger.LogWarning("Confirming email addresses needs SMTP_HOST.");
            return ("The email could not be sent.", "EMAIL_NOT_SENT");
        }

        var code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6");
        var now = DateTime.UtcNow;
        if (!await repository.TrySaveEmailCodeAsync(userId, address, Hash(code), now, now - MinInterval, cancellationToken))
        {
            return ("Wait a minute before you ask for another code.", "EMAIL_CODE_TOO_SOON");
        }

        return await emailSender.TrySendAsync(
            address,
            NotificationEmailTemplates.RenderEmailCode(code, (int)ValidFor.TotalMinutes, preference.Language),
            $"confirmation of the address of user {userId}",
            metrics,
            logger,
            cancellationToken)
            ? null
            : ("The email could not be sent.", "EMAIL_NOT_SENT");
    }

    public Task<bool> ConfirmAsync(Guid userId, string? code, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        return repository.TryConfirmEmailAsync(
            userId, Hash(code?.Trim() ?? string.Empty), now, now - ValidFor, MaxAttempts, cancellationToken);
    }

    /// <summary>Only keeps the code out of sight: with so few codes the time and the attempts are what protects it.</summary>
    private static string Hash(string code)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code)));
    }
}
