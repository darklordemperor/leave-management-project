namespace LeaveManagement.Identity.Contracts;

/// <summary>A user whose account HR is just deactivating or reactivating.</summary>
/// <param name="ActorUserId">The HR admin.</param>
/// <param name="UserId">Identifier of the user.</param>
/// <param name="Username">Username of the user.</param>
/// <param name="Role">Role of the user.</param>
/// <param name="IsActive">What the account will be.</param>
/// <param name="ReplacementManagerId">Active manager who takes over the team, when HR chose one.</param>
/// <param name="ReplacementManagerUsername">Username of that manager.</param>
/// <param name="ChangedAt">Time in UTC.</param>
/// <param name="LastDayIsOver">The account closes by itself, so a missing replacement must not stop it.</param>
public sealed record UserStatusChange(
    Guid ActorUserId,
    Guid UserId,
    string Username,
    UserRole Role,
    bool IsActive,
    Guid? ReplacementManagerId,
    string? ReplacementManagerUsername,
    DateTime ChangedAt,
    bool LastDayIsOver = false);

/// <summary>
/// For modules that have work left when somebody leaves. Runs in the transaction that changes the account, which may run
/// twice, and what it changes is saved together with the account.
/// </summary>
public interface IUserStatusHandler
{
    /// <summary>Returns why the change is not possible, before it changed anything, or null.</summary>
    Task<string?> HandleAsync(UserStatusChange change, CancellationToken cancellationToken);
}
