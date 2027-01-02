using System.Text.Json;
using LeaveManagement.Notifications.Domain;
using LeaveManagement.Shared.Security;

namespace LeaveManagement.Notifications;

internal sealed record EmailContent(string Address, string Subject, string PlainText, string Html);

internal sealed record PushContent(Guid SubscriptionId, string Payload);

/// <summary>
/// Puts emails and push messages into the database, together with the other changes of the caller.
/// <see cref="OutgoingMessageSender"/> sends them, so none is lost when the mail server is away or the API stops.
/// </summary>
internal sealed class OutgoingMessages(
    IOutgoingMessageRepository repository,
    SecretBox secrets,
    IConfiguration configuration)
{
    private const string Purpose = "outgoing-message";

    public bool CanSendEmail => !string.IsNullOrWhiteSpace(configuration["SMTP_HOST"]);

    public void AddEmail(
        string address,
        (string Subject, string PlainText, string Html) email,
        DateTime expiresAt)
    {
        Add(OutgoingChannel.Email, new EmailContent(address, email.Subject, email.PlainText, email.Html), expiresAt);
    }

    public void AddPush(Guid subscriptionId, string payload, DateTime expiresAt)
    {
        Add(OutgoingChannel.Push, new PushContent(subscriptionId, payload), expiresAt);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        return repository.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Null when it was encrypted with another key.</summary>
    public static T? Read<T>(OutgoingMessage message, SecretBox secrets) where T : class
    {
        return secrets.Decrypt(message.EncryptedContent, Purpose, message.Id) is { } content
            ? JsonSerializer.Deserialize<T>(content)
            : null;
    }

    private void Add<T>(OutgoingChannel channel, T content, DateTime expiresAt)
    {
        var id = Guid.CreateVersion7();
        var now = DateTime.UtcNow;
        repository.Add(new OutgoingMessage
        {
            Id = id,
            Channel = channel,
            EncryptedContent = secrets.Encrypt(JsonSerializer.SerializeToUtf8Bytes(content), Purpose, id),
            NextAttemptAt = now,
            ExpiresAt = expiresAt,
            CreatedAt = now
        });
    }
}
