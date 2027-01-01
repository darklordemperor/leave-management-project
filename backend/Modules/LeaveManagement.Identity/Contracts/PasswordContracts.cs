namespace LeaveManagement.Identity.Contracts;

/// <summary>Request for a signed-in user to change their own password.</summary>
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

/// <summary>Request for an HR admin to reset a user's password.</summary>
public sealed record AdminResetPasswordRequest(string NewPassword);

/// <summary>Request for an email with a link to choose a new password.</summary>
public sealed record ForgotPasswordRequest(string Username);

/// <summary>Request to set a new password with the token of an emailed link.</summary>
public sealed record ResetPasswordRequest(string Token, string NewPassword);

/// <summary>For changes that a stolen access token alone must not be able to make.</summary>
public interface IPasswordVerifier
{
    Task<bool> VerifyPasswordAsync(Guid userId, string? password, CancellationToken cancellationToken);
}

/// <summary>Administrative password reset contract.</summary>
public interface IPasswordAdminService
{
    Task<(bool Found, string? Error)> ResetPasswordAsync(Guid userId, string newPassword, CancellationToken cancellationToken);
}
