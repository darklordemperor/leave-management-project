namespace LeaveManagement.Identity.Domain;

/// <summary>Replaces one code of the authenticator app, for somebody who lost the phone. Deleted when it is used.</summary>
internal sealed class RecoveryCode
{
    public Guid UserId { get; set; }
    public string CodeHash { get; set; } = string.Empty;
}
