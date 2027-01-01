namespace LeaveManagement.Leave.Domain;

internal sealed class ActivityLog
{
    public Guid Id { get; set; }
    public Guid ActorUserId { get; set; }
    public ActivityAction Action { get; set; }
    public string Message { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public Guid? LeaveRequestId { get; set; }

    public LeaveRequest? LeaveRequest { get; set; }

    public static ActivityLog ForSettings(Guid hrAdminUserId, string message) => new()
    {
        Id = Guid.NewGuid(),
        ActorUserId = hrAdminUserId,
        Action = ActivityAction.SettingsChanged,
        Message = message,
        CreatedAt = DateTime.UtcNow
    };
}
