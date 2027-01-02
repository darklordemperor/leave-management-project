namespace LeaveManagement.Notifications.Contracts;

/// <summary>Another system that gets messages about approved leave.</summary>
/// <param name="Id">The webhook.</param>
/// <param name="Name">What HR calls it.</param>
/// <param name="Url">Where the messages go.</param>
/// <param name="CreatedAt">When HR added it.</param>
/// <param name="LastDeliveredAt">When the last message arrived.</param>
/// <param name="Waiting">Messages that are on their way, or wait for the next attempt.</param>
/// <param name="Failed">Messages that were given up after the last attempt.</param>
/// <param name="LastError">Why the newest of the waiting and failed messages did not arrive.</param>
public sealed record WebhookResponse(
    Guid Id,
    string Name,
    string Url,
    DateTime CreatedAt,
    DateTime? LastDeliveredAt = null,
    int Waiting = 0,
    int Failed = 0,
    string? LastError = null);

/// <param name="Name">What HR calls it.</param>
/// <param name="Url">An address with https.</param>
public sealed record CreateWebhookRequest(string? Name, string? Url);

/// <param name="Webhook">The new webhook.</param>
/// <param name="Secret">Checks the signature of the messages. Nobody can see it again.</param>
public sealed record CreatedWebhookResponse(WebhookResponse Webhook, string Secret);
