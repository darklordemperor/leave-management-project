namespace LeaveManagement.Identity.Domain;

/// <summary>Lets another system, such as payroll, read approved leave without an account.</summary>
internal sealed class ApiKey
{
    public const int MaxNameLength = 100;
    public const int MaxCount = 20;

    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;

    /// <summary>Only the hash, so that a copy of the database does not open anything.</summary>
    public string KeyHash { get; set; } = string.Empty;

    /// <summary>The first characters, by which HR recognizes the key.</summary>
    public string Start { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }
    public DateTime? ExpiresAt { get; set; }

    /// <summary>To find keys that nobody needs any more. Not exact, so that not every request writes.</summary>
    public DateTime? LastUsedAt { get; set; }
}
