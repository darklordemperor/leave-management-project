namespace LeaveManagement.Identity.Contracts;

/// <summary>Brings a password reset link to its user. Implemented by the module that knows the email addresses.</summary>
public interface IPasswordResetSender
{
    /// <summary>Returns false when the link did not go out, for example because the user has no email address.</summary>
    Task<bool> SendAsync(Guid userId, string token, TimeSpan validFor, CancellationToken cancellationToken);
}
