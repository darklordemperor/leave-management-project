namespace LeaveManagement.Leave.Domain;

internal sealed class CalendarFeedToken
{
    public Guid UserId { get; set; }
    public string Token { get; set; } = string.Empty;
    public DateTime UpdatedAt { get; set; }
}
