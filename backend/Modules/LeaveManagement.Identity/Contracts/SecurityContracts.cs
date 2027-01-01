using LeaveManagement.Shared.Api;

namespace LeaveManagement.Identity.Contracts;

/// <summary>Audit entry for a login attempt.</summary>
public sealed record LoginAttemptResponse(
    Guid Id,
    string Username,
    bool Succeeded,
    string? FailureReason,
    string? IpAddress,
    DateTime CreatedAt);

/// <summary>Allows HR admins to inspect login audit history.</summary>
public interface ILoginAuditService
{
    Task<Page<LoginAttemptResponse>> ListLoginHistoryAsync(PageRequest page, CancellationToken cancellationToken);
}

/// <summary>Request to activate or deactivate a user account.</summary>
/// <param name="IsActive">What the account should be.</param>
/// <param name="ReplacementManagerUsername">Who takes over the team. Needed to deactivate a manager who has one.</param>
public sealed record SetUserStatusRequest(bool IsActive, string? ReplacementManagerUsername = null);

/// <summary>Request to make an employee a manager, or the reverse.</summary>
/// <param name="Role">Manager or Employee.</param>
/// <param name="ManagerUsername">Who decides about the leave of a new employee. Without one it is HR.</param>
/// <param name="ReplacementManagerUsername">Who takes over the team. Needed when the manager has one.</param>
public sealed record ChangeUserRoleRequest(
    string Role,
    string? ManagerUsername = null,
    string? ReplacementManagerUsername = null);

/// <summary>Administrative user account controls (deactivation and manual unlock).</summary>
public interface IUserAccountAdminService
{
    Task<(bool Found, string? Error)> SetActiveStatusAsync(
        Guid actorUserId,
        Guid targetUserId,
        SetUserStatusRequest request,
        CancellationToken cancellationToken);

    /// <summary>
    /// Deactivates somebody whose last working day is over. Also without a replacement: then HR decides about the team.
    /// </summary>
    Task CloseAccountAsync(
        Guid actorUserId,
        Guid targetUserId,
        Guid? replacementManagerId,
        CancellationToken cancellationToken);

    Task<(bool Found, string? Error)> ChangeRoleAsync(
        Guid actorUserId,
        Guid targetUserId,
        ChangeUserRoleRequest request,
        CancellationToken cancellationToken);

    Task<bool> UnlockAccountAsync(Guid targetUserId, CancellationToken cancellationToken);

    /// <summary>Turns off the two-step sign-in of somebody who lost the phone. Returns false when there is no such user.</summary>
    Task<bool> ResetTwoFactorAsync(Guid targetUserId, CancellationToken cancellationToken);
}
