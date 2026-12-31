namespace LeaveManagement.Leave.Domain;

internal sealed class LeaveReminder
{
    public Guid Id { get; set; }
    public Guid LeaveRequestId { get; set; }
    public string ReminderType { get; set; } = string.Empty;
    public DateTime SentAt { get; set; }
}
