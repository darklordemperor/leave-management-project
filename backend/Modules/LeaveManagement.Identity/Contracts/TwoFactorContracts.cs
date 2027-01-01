namespace LeaveManagement.Identity.Contracts;

/// <param name="Enabled">Whether signing in needs a code.</param>
/// <param name="RecoveryCodesLeft">How many are not used yet.</param>
public sealed record TwoFactorStatusResponse(bool Enabled, int RecoveryCodesLeft);

/// <param name="Secret">To type into the app when it cannot read the QR code.</param>
/// <param name="Uri">The content of the QR code.</param>
public sealed record TwoFactorSetupResponse(string Secret, string Uri);

/// <param name="RecoveryCodes">Each replaces one code of the app. They are shown only now.</param>
public sealed record TwoFactorEnabledResponse(IReadOnlyList<string> RecoveryCodes);

public sealed record SetUpTwoFactorRequest(string? CurrentPassword);

/// <param name="Code">The six digits that the app shows.</param>
public sealed record EnableTwoFactorRequest(string? Code);

/// <param name="CurrentPassword">The password of the user.</param>
/// <param name="Code">The six digits that the app shows, or a recovery code.</param>
public sealed record DisableTwoFactorRequest(string? CurrentPassword, string? Code);
