namespace LeaveManagement.Leave.Domain;

/// <summary>A department that HR keeps. Profiles have its name, which changes together with it.</summary>
internal sealed class Department
{
    public const int MaxNameLength = 100;

    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Name { get; set; }

    /// <summary>The name without upper and lower case, so that none exists twice.</summary>
    public required string NameKey { get; set; }

    public DateTime CreatedAt { get; init; }

    /// <summary>Without spaces around it, or two in a row.</summary>
    public static string Normalize(string? name)
    {
        return string.Join(' ', (name ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    public static string KeyOf(string? name) => Normalize(name).ToLowerInvariant();
}
