namespace LeaveManagement.Notifications.Domain;

/// <summary>A browser that shows notifications also while the app is closed.</summary>
internal sealed class PushSubscription
{
    public const int MaxEndpointLength = 1000;
    public const int MaxPerUser = 10;

    public Guid Id { get; set; }
    public Guid UserId { get; set; }

    /// <summary>The address at the push service of the browser.</summary>
    public string Endpoint { get; set; } = string.Empty;

    /// <summary>The public key of the browser, so that the push service cannot read the messages.</summary>
    public string P256dh { get; set; } = string.Empty;

    public string Auth { get; set; } = string.Empty;
    public string Language { get; set; } = "en";
    public DateTime CreatedAt { get; set; }
}
