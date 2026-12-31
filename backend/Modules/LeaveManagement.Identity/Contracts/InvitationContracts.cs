using LeaveManagement.Shared.Api;

namespace LeaveManagement.Identity.Contracts;

/// <summary>Request to create a single-use registration invitation.</summary>
public sealed record CreateInvitationRequest(
    string Role,
    string? ManagerUsername = null,
    int? ExpiresInDays = null);

/// <summary>Invitation details returned to HR administrators.</summary>
public sealed record InvitationResponse(
    Guid Id,
    string Code,
    string Role,
    string? ManagerUsername,
    DateTime CreatedAt,
    DateTime ExpiresAt,
    DateTime? UsedAt);

/// <summary>Manages HR-issued registration invitations.</summary>
public interface IInvitationService
{
    Task<InvitationResponse> CreateAsync(Guid hrAdminUserId, CreateInvitationRequest request, CancellationToken cancellationToken);

    Task<Page<InvitationResponse>> ListAsync(PageRequest page, CancellationToken cancellationToken);

    Task<bool> DeleteAsync(Guid invitationId, CancellationToken cancellationToken);
}
