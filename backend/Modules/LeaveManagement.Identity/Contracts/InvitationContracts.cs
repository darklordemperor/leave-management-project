using LeaveManagement.Shared.Api;

namespace LeaveManagement.Identity.Contracts;

/// <summary>Request to create a single-use registration invitation.</summary>
/// <param name="Role">HRAdmin, Manager, or Employee.</param>
/// <param name="ManagerUsername">Only for employees.</param>
/// <param name="ExpiresInDays">1 to 90, and 7 when it is missing.</param>
/// <param name="Name">Who it is for, so that HR knows which code goes to whom.</param>
public sealed record CreateInvitationRequest(
    string Role,
    string? ManagerUsername = null,
    int? ExpiresInDays = null,
    string? Name = null);

/// <summary>One line of a file with people to invite.</summary>
/// <param name="Line">Its number in the file.</param>
/// <param name="Name">Who it is for.</param>
/// <param name="Role">Manager or Employee.</param>
/// <param name="ManagerUsername">The manager of an employee.</param>
/// <param name="Error">What is wrong with it, or null.</param>
public sealed record InvitationRow(int Line, string Name, string Role, string? ManagerUsername, string? Error);

/// <param name="Rows">Every line of the file.</param>
/// <param name="Created">The new invitations. Empty for a check, and when a line has an error.</param>
public sealed record ImportInvitationsResponse(
    IReadOnlyList<InvitationRow> Rows,
    IReadOnlyList<InvitationResponse> Created);

/// <summary>Invitation details returned to HR administrators.</summary>
public sealed record InvitationResponse(
    Guid Id,
    string Code,
    string Role,
    string? ManagerUsername,
    DateTime CreatedAt,
    DateTime ExpiresAt,
    DateTime? UsedAt,
    string? Name = null);

/// <summary>Manages HR-issued registration invitations.</summary>
public interface IInvitationService
{
    Task<InvitationResponse> CreateAsync(Guid hrAdminUserId, CreateInvitationRequest request, CancellationToken cancellationToken);

    /// <summary>Invites everybody in the file, or nobody when a line has an error. With checkOnly it only reads the file.</summary>
    Task<(ImportInvitationsResponse? Result, string? Error)> ImportAsync(
        Guid hrAdminUserId,
        IFormFile file,
        int? expiresInDays,
        bool checkOnly,
        CancellationToken cancellationToken);

    Task<Page<InvitationResponse>> ListAsync(PageRequest page, CancellationToken cancellationToken);

    Task<bool> DeleteAsync(Guid invitationId, CancellationToken cancellationToken);
}
