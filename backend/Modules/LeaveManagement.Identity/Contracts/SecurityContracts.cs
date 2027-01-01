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
public sealed record SetUserStatusRequest(bool IsActive);

/// <summary>Administrative user account controls (deactivation and manual unlock).</summary>
public interface IUserAccountAdminService
{
    Task<(bool Found, string? Error)> SetActiveStatusAsync(Guid actorUserId, Guid targetUserId, bool isActive, CancellationToken cancellationToken);
    Task<bool> UnlockAccountAsync(Guid targetUserId, CancellationToken cancellationToken);
}
