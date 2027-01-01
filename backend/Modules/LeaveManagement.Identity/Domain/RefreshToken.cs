namespace LeaveManagement.Identity.Domain;

internal sealed class RefreshToken
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }

    /// <summary>The sign-in it comes from: each refresh replaces the token by another one of the same family.</summary>
    public Guid FamilyId { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public bool IsRevoked { get; set; }

    /// <summary>When another token replaced it. Null when it was revoked for another reason, such as a logout.</summary>
    public DateTime? RotatedAt { get; set; }
    public DateTime CreatedAt { get; set; }

    /// <summary>When the user signed in, which every token of the family keeps.</summary>
    public DateTime SessionStartedAt { get; set; }

    public string? IpAddress { get; set; }
    public string? UserAgent { get; set; }

    public User? User { get; set; }
}
