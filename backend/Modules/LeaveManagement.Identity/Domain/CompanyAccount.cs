namespace LeaveManagement.Identity.Domain;

/// <summary>The account at Microsoft, Google, or another provider with which a user can sign in.</summary>
internal sealed class CompanyAccount
{
    public Guid UserId { get; init; }

    /// <summary>The provider, as it writes itself into its tokens.</summary>
    public required string Issuer { get; set; }

    /// <summary>The user at the provider. Unlike the email address it never goes to somebody else.</summary>
    public required string Subject { get; set; }

    /// <summary>Only to show it.</summary>
    public string? Email { get; set; }

    public DateTime LinkedAt { get; set; }
}
