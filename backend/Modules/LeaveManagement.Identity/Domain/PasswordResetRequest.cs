namespace LeaveManagement.Identity.Domain;

/// <summary>
/// Somebody asked for a link. Saved as it was typed, also when nobody has this name: otherwise the time of the answer would
/// tell whether the user exists.
/// </summary>
internal sealed class PasswordResetRequest
{
    public Guid Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}
