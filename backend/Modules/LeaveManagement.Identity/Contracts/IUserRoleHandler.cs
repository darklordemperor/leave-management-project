namespace LeaveManagement.Identity.Contracts;

/// <summary>A manager who becomes an employee, or the reverse.</summary>
/// <param name="ActorUserId">The HR admin.</param>
/// <param name="UserId">Identifier of the user.</param>
/// <param name="Username">Username of the user.</param>
/// <param name="Role">The new role.</param>
/// <param name="ManagerId">Active manager of somebody who becomes an employee, when HR chose one.</param>
/// <param name="ReplacementManagerId">Active manager who takes over the team, when HR chose one.</param>
/// <param name="ReplacementManagerUsername">Username of that manager.</param>
/// <param name="ChangedAt">Time in UTC.</param>
public sealed record UserRoleChange(
    Guid ActorUserId,
    Guid UserId,
    string Username,
    UserRole Role,
    Guid? ManagerId,
    Guid? ReplacementManagerId,
    string? ReplacementManagerUsername,
    DateTime ChangedAt);

/// <summary>
/// For modules that keep different data about managers and employees. Runs in the transaction that changes the role, which
/// may run twice, and what it changes is saved together with the role.
/// </summary>
public interface IUserRoleHandler
{
    /// <summary>Returns why the change is not possible, before it changed anything, or null.</summary>
    Task<string?> HandleAsync(UserRoleChange change, CancellationToken cancellationToken);
}
