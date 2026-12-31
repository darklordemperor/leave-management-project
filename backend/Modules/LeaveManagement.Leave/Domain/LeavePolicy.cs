namespace LeaveManagement.Leave.Domain;

internal sealed class LeavePolicy
{
    public const int SingletonId = 1;

    public int Id { get; set; } = SingletonId;
    public decimal DefaultAnnualDays { get; set; } = 10m;
    public decimal DefaultSickDays { get; set; } = 5m;
    public int AnnualMinNoticeDays { get; set; }
    public decimal SickAttachmentThresholdDays { get; set; }
    public DateTime UpdatedAt { get; set; }
}
