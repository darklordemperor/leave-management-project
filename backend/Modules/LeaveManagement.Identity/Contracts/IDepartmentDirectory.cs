namespace LeaveManagement.Identity.Contracts;

/// <summary>The departments that HR keeps. The module that owns the profiles implements it.</summary>
public interface IDepartmentDirectory
{
    Task<IReadOnlyList<string>> ListNamesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// The name as HR wrote it, or null when there is no such department. As long as HR has no list, every name is fine.
    /// </summary>
    Task<string?> ResolveAsync(string? name, CancellationToken cancellationToken);
}
