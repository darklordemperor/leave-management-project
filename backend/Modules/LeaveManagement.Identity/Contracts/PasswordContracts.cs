namespace LeaveManagement.Identity.Contracts;

/// <summary>Request for a signed-in user to change their own password.</summary>
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

/// <summary>Request for an HR admin to reset a user's password.</summary>
public sealed record AdminResetPasswordRequest(string NewPassword);

/// <summary>Administrative password reset contract.</summary>
public interface IPasswordAdminService
{
    Task<(bool Found, string? Error)> ResetPasswordAsync(Guid userId, string newPassword, CancellationToken cancellationToken);
}
