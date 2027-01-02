using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace LeaveManagement.Notifications;

internal interface INotificationEmailSender
{
    /// <exception cref="MessageRefusedException">The mail server will never take an email for this address.</exception>
    Task SendAsync(string toAddress, string subject, string plainTextBody, string htmlBody, CancellationToken cancellationToken);
}

internal sealed class SmtpNotificationEmailSender(
    IConfiguration configuration,
    ILogger<SmtpNotificationEmailSender> logger) : INotificationEmailSender
{
    public async Task SendAsync(
        string toAddress,
        string subject,
        string plainTextBody,
        string htmlBody,
        CancellationToken cancellationToken)
    {
        var host = configuration["SMTP_HOST"];
        if (string.IsNullOrWhiteSpace(host))
        {
            return;
        }

        var port = int.TryParse(configuration["SMTP_PORT"], out var p) ? p : 1025;
        var from = configuration["SMTP_FROM"] ?? "noreply@leave-management.local";
        var useSsl = bool.TryParse(configuration["SMTP_USE_SSL"], out var ssl) && ssl;

        var message = new MimeMessage();
        message.From.Add(MailboxAddress.Parse(from));
        message.To.Add(MailboxAddress.Parse(toAddress));
        message.Subject = subject;
        message.Body = new BodyBuilder
        {
            TextBody = plainTextBody,
            HtmlBody = htmlBody
        }.ToMessageBody();

        var socketOptions = useSsl
            ? (port == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls)
            : SecureSocketOptions.None;

        using var client = new SmtpClient();
        await client.ConnectAsync(host, port, socketOptions, cancellationToken);

        if (configuration["SMTP_USERNAME"] is { Length: > 0 } username)
        {
            await client.AuthenticateAsync(username, configuration["SMTP_PASSWORD"] ?? string.Empty, cancellationToken);
        }

        try
        {
            await client.SendAsync(new SendRequest(message), cancellationToken);
        }
        catch (SmtpCommandException ex)
            when (ex.ErrorCode == SmtpErrorCode.RecipientNotAccepted && (int)ex.StatusCode >= 500)
        {
            // The address does not exist. Without the answer of the server, which has the address in it
            throw new MessageRefusedException($"The mail server refused the recipient with {(int)ex.StatusCode}");
        }

        await client.DisconnectAsync(quit: true, cancellationToken);
        logger.LogInformation("Sent notification email to {Recipient}.", toAddress);
    }
}
