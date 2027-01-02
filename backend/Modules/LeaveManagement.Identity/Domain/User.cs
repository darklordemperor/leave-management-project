using LeaveManagement.Identity.Contracts;

namespace LeaveManagement.Identity.Domain;

internal sealed class User
{
    public const int MaxUsernameLength = 100;

    public Guid Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public UserRole Role { get; set; }
    public string? RegisterKey { get; set; }
    public int FailedLoginAttempts { get; set; }
    public DateTime? LockoutEndUtc { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime? DeactivatedAt { get; set; }
    public DateTime CreatedAt { get; set; }

    /// <summary>Encrypted, because unlike a password the API has to read it. Also there while the user sets it up.</summary>
    public string? TwoFactorSecret { get; set; }

    /// <summary>From then on signing in needs a code.</summary>
    public DateTime? TwoFactorEnabledAt { get; set; }

    /// <summary>The time step of the last code, so none works twice.</summary>
    public long? TwoFactorLastStep { get; set; }

    public ICollection<RefreshToken> RefreshTokens { get; set; } = [];
}
