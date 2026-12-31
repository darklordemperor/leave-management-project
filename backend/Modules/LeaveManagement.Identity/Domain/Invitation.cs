using LeaveManagement.Identity.Contracts;

namespace LeaveManagement.Identity.Domain;

internal sealed class Invitation
{
    public Guid Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public UserRole Role { get; set; }
    public Guid? ManagerId { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? UsedAt { get; set; }
    public Guid? UsedByUserId { get; set; }
}
