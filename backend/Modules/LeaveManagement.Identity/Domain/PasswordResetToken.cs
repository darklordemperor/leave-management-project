namespace LeaveManagement.Identity.Domain;

/// <summary>A link to choose a new password. Each user has at most one: a new link replaces the one before.</summary>
internal sealed class PasswordResetToken
{
    public Guid UserId { get; set; }

    /// <summary>Only the hash is saved, so nobody who reads the database can use it.</summary>
    public string TokenHash { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
}
