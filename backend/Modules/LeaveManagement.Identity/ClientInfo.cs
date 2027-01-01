namespace LeaveManagement.Identity;

/// <summary>Where a request comes from, so that users recognize their devices.</summary>
internal sealed record ClientInfo(string? IpAddress, string? UserAgent)
{
    public const int MaxUserAgentLength = 300;

    public static ClientInfo Of(HttpContext context)
    {
        var userAgent = context.Request.Headers.UserAgent.ToString();
        return new ClientInfo(
            context.Connection.RemoteIpAddress?.ToString(),
            userAgent.Length switch
            {
                0 => null,
                > MaxUserAgentLength => userAgent[..MaxUserAgentLength],
                _ => userAgent
            });
    }
}
