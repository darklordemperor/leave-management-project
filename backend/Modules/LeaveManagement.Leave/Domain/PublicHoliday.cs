namespace LeaveManagement.Leave.Domain;

internal sealed class PublicHoliday
{
    public const int MaxNameLength = 150;

    public Guid Id { get; set; }
    public DateOnly Date { get; set; }
    public string Name { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}
