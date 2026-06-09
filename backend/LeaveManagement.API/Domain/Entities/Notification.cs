using LeaveManagement.API.Domain.Enums;

namespace LeaveManagement.API.Domain.Entities;

public sealed class Notification
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Message { get; set; } = string.Empty;
    public NotificationType Type { get; set; }
    public bool IsRead { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? LeaveRequestId { get; set; }

    public User? User { get; set; }
    public LeaveRequest? LeaveRequest { get; set; }
}
