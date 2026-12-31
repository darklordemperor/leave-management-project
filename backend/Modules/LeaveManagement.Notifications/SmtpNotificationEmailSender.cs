using System.Net;
using System.Net.Mail;

namespace LeaveManagement.Notifications;

internal interface INotificationEmailSender
{
    Task SendAsync(string toAddress, string subject, string body, CancellationToken cancellationToken);
}

internal sealed class SmtpNotificationEmailSender(
    IConfiguration configuration,
    ILogger<SmtpNotificationEmailSender> logger) : INotificationEmailSender
{
    public async Task SendAsync(string toAddress, string subject, string body, CancellationToken cancellationToken)
    {
        var host = configuration["SMTP_HOST"];
        if (string.IsNullOrWhiteSpace(host))
        {
            return;
        }

        var port = int.TryParse(configuration["SMTP_PORT"], out var p) ? p : 1025;
        var from = configuration["SMTP_FROM"] ?? "noreply@leave-management.local";
        var useSsl = bool.TryParse(configuration["SMTP_USE_SSL"], out var ssl) && ssl;

        using var client = new SmtpClient(host, port) { EnableSsl = useSsl };
        if (configuration["SMTP_USERNAME"] is { Length: > 0 } username)
        {
            client.Credentials = new NetworkCredential(username, configuration["SMTP_PASSWORD"] ?? string.Empty);
        }

        using var mail = new MailMessage(from, toAddress, subject, body);
        await client.SendMailAsync(mail, cancellationToken);
        logger.LogInformation("Sent notification email to {Recipient}.", toAddress);
    }
}
