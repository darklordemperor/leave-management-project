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
