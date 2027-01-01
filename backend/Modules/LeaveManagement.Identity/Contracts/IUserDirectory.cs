using LeaveManagement.Shared.Api;

namespace LeaveManagement.Identity.Contracts;

public sealed record UserSummary(
    Guid Id,
    string Username,
    UserRole Role,
    DateTime CreatedAt,
    bool IsActive = true,
    bool IsLockedOut = false,
    bool HasTwoFactor = false);

/// <summary>What other modules may know about users.</summary>
public interface IUserDirectory
{
    /// <summary>All users, newest first.</summary>
    Task<IReadOnlyList<UserSummary>> ListUsersAsync(CancellationToken cancellationToken);

    /// <summary>One page of users, newest first, with optional username search and role filter.</summary>
    Task<Page<UserSummary>> ListUsersPageAsync(
        PageRequest page,
        string? search = null,
        UserRole? role = null,
        CancellationToken cancellationToken = default);

    /// <summary>Finds one user by id, or null.</summary>
    Task<UserSummary?> FindUserAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Finds an active manager by username, or null.</summary>
    Task<UserSummary?> FindManagerByUsernameAsync(string username, CancellationToken cancellationToken);

    /// <summary>Everybody with the role who can sign in.</summary>
    Task<IReadOnlyList<Guid>> ListActiveUserIdsAsync(UserRole role, CancellationToken cancellationToken);

    /// <summary>Usernames by user id. Unknown ids are left out.</summary>
    Task<IReadOnlyDictionary<Guid, string>> GetUsernamesAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken);
}
