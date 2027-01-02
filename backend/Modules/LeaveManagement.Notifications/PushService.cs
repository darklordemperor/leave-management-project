using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text.Json;
using LeaveManagement.Notifications.Contracts;
using LeaveManagement.Notifications.Domain;
using LeaveManagement.Shared.Data;

namespace LeaveManagement.Notifications;

/// <summary>
/// Notifications on a phone or computer while the app is closed. They only say that something happened, because they can be
/// on a locked screen that others see.
/// </summary>
internal sealed class PushService(
    IPushSubscriptionRepository subscriptions,
    OutgoingMessages outgoing,
    ITransactionRunner transactions,
    PushKeys keys,
    IConfiguration configuration)
{
    public const string Off = "Push messages are not set up on this server";
    public const string InvalidSubscription = "This browser cannot get push messages";

    /// <summary>
    /// The services of Chrome, Edge, Firefox, and Safari. The server calls the address, so it must not be just any, such as
    /// one in the internal network.
    /// </summary>
    private static readonly string[] Hosts =
    [
        "fcm.googleapis.com", "updates.push.services.mozilla.com", ".push.services.mozilla.com", ".push.apple.com",
        ".notify.windows.com"
    ];

    public PushSettingsResponse GetSettings() => new(keys.PublicKey);

    /// <summary>Returns why it did not work, or null.</summary>
    public async Task<string?> SubscribeAsync(
        Guid userId,
        PushSubscriptionRequest request,
        CancellationToken cancellationToken)
    {
        if (keys.PublicKey is null)
        {
            return Off;
        }

        if (!IsPushService(request.Endpoint) || !HasKeys(request))
        {
            return InvalidSubscription;
        }

        var subscription = new PushSubscription
        {
            Id = Guid.CreateVersion7(),
            UserId = userId,
            Endpoint = request.Endpoint!,
            P256dh = request.P256dh!,
            Auth = request.Auth!,
            Language = NotificationEmailTemplates.NormalizeLanguage(request.Language),
            CreatedAt = DateTime.UtcNow
        };
        await transactions.RunAsync(async token =>
        {
            await subscriptions.SaveAsync(subscription, token);
            return true;
        }, cancellationToken);
        return null;
    }

    public Task UnsubscribeAsync(Guid userId, string? endpoint, CancellationToken cancellationToken)
    {
        return subscriptions.DeleteAsync(userId, endpoint ?? string.Empty, cancellationToken);
    }

    /// <summary>For every browser of the user. Saved together with the notification.</summary>
    public async Task AddAsync(Notification notification, CancellationToken cancellationToken)
    {
        if (keys.PublicKey is null)
        {
            return;
        }

        foreach (var subscription in await subscriptions.ListAsync(notification.UserId, cancellationToken))
        {
            outgoing.AddPush(
                subscription.Id,
                Render(notification.Id, notification.Type, subscription.Language),
                DateTime.UtcNow + PushClient.KeepFor);
        }
    }

    internal static string Render(Guid id, NotificationType type, string language)
    {
        var thai = language == "th";
        var body = type switch
        {
            NotificationType.PendingReminder or NotificationType.CancellationRequested
                or NotificationType.SecondApprovalNeeded or NotificationType.OvertimeRequested =>
                thai ? "มีคำขอรอคุณพิจารณา" : "A request is waiting for your decision",
            NotificationType.RequestApproved or NotificationType.RequestRejected or NotificationType.RequestExpired
                or NotificationType.CancellationApproved or NotificationType.CancellationDeclined
                or NotificationType.LeaveForwardedToHr or NotificationType.OvertimeApproved
                or NotificationType.OvertimeRejected =>
                thai ? "คำขอของคุณมีความคืบหน้า" : "There is news about your request",
            _ => thai ? "คุณมีการแจ้งเตือนใหม่" : "You have a new notification"
        };
        return JsonSerializer.Serialize(
            new { id, title = thai ? "ระบบจัดการวันลา" : "Leave Management", body, lang = language },
            JsonSerializerOptions.Web);
    }

    private bool IsPushService(string? endpoint)
    {
        if (endpoint is not { Length: > 0 and <= PushSubscription.MaxEndpointLength }
            || !Uri.TryCreate(endpoint, UriKind.Absolute, out var uri)
            || uri.UserInfo.Length > 0)
        {
            return false;
        }

        var own = (configuration["PUSH_EXTRA_HOSTS"] ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return own.Contains(uri.Host, StringComparer.OrdinalIgnoreCase)
            ? uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp
            : uri.Scheme == Uri.UriSchemeHttps
              && uri.IsDefaultPort
              && Hosts.Any(host => host[0] == '.'
                  ? uri.Host.EndsWith(host, StringComparison.OrdinalIgnoreCase)
                  : uri.Host.Equals(host, StringComparison.OrdinalIgnoreCase));
    }

    private static bool HasKeys(PushSubscriptionRequest request)
    {
        try
        {
            using var key = PushKeys.Read(Base64Url.DecodeFromChars(request.P256dh ?? string.Empty));
            return Base64Url.DecodeFromChars(request.Auth ?? string.Empty).Length == 16;
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or ArgumentException)
        {
            return false;
        }
    }
}
