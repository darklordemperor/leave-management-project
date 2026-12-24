namespace LeaveManagement.Identity.Contracts;

public sealed record UserSummary(Guid Id, string Username, UserRole Role, DateTime CreatedAt);

/// <summary>What other modules may know about users.</summary>
public interface IUserDirectory
{
    /// <summary>All users, newest first.</summary>
    Task<IReadOnlyList<UserSummary>> ListUsersAsync(CancellationToken cancellationToken);

    /// <summary>Usernames by user id. Unknown ids are left out.</summary>
    Task<IReadOnlyDictionary<Guid, string>> GetUsernamesAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken);
}
