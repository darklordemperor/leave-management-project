namespace LeaveManagement.Identity.Domain;

internal sealed class LoginAttempt
{
    public Guid Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public Guid? UserId { get; set; }
    public bool Succeeded { get; set; }
    public string? FailureReason { get; set; }
    public string? IpAddress { get; set; }
    public DateTime CreatedAt { get; set; }
}
