namespace LeaveManagement.Notifications.Contracts;

/// <param name="PublicKey">What the browser needs to subscribe. Null when push messages are not set up.</param>
public sealed record PushSettingsResponse(string? PublicKey);

/// <summary>What the browser says about itself.</summary>
/// <param name="Endpoint">The address at the push service of the browser.</param>
/// <param name="P256dh">The public key of the browser, as Base64Url.</param>
/// <param name="Auth">The secret of the browser, as Base64Url.</param>
/// <param name="Language">en or th.</param>
public sealed record PushSubscriptionRequest(string? Endpoint, string? P256dh, string? Auth, string? Language = null);

/// <param name="Endpoint">The address with which the browser subscribed.</param>
public sealed record PushUnsubscribeRequest(string? Endpoint);
