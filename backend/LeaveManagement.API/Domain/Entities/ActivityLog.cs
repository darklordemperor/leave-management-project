using LeaveManagement.API.Domain.Enums;

namespace LeaveManagement.API.Domain.Entities;

public sealed class ActivityLog
{
    public Guid Id { get; set; }
    public Guid ActorUserId { get; set; }
    public ActivityAction Action { get; set; }
    public string Message { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public Guid? LeaveRequestId { get; set; }

    public User? Actor { get; set; }
    public LeaveRequest? LeaveRequest { get; set; }
}
