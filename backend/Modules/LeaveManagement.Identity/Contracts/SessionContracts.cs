namespace LeaveManagement.Identity.Contracts;

/// <summary>A device on which the user is signed in.</summary>
/// <param name="Id">Identifier of the session, to end it.</param>
/// <param name="UserAgent">What the browser says about itself.</param>
/// <param name="IpAddress">Address of the last use.</param>
/// <param name="StartedAt">When the user signed in, in UTC.</param>
/// <param name="LastUsedAt">When the tokens were renewed last, in UTC.</param>
/// <param name="IsCurrent">Whether it is the session that asks.</param>
public sealed record SessionResponse(
    Guid Id,
    string? UserAgent,
    string? IpAddress,
    DateTime StartedAt,
    DateTime LastUsedAt,
    bool IsCurrent);
