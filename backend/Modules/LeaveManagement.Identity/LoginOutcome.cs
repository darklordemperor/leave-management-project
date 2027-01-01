namespace LeaveManagement.Identity;

internal enum LoginStatus
{
    SignedIn,
    InvalidCredentials,
    Locked,
    Deactivated,
    PasswordChangeRequired,
    TwoFactorRequired,
    TwoFactorInvalid
}

/// <param name="Tokens">Only when signed in.</param>
/// <param name="Problem">What is wrong with the new password, when one was sent.</param>
internal sealed record LoginOutcome(LoginStatus Status, AuthResult? Tokens = null, string? Problem = null);
