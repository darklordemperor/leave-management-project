using LeaveManagement.Leave.Contracts;

namespace LeaveManagement.Leave.Domain;

internal sealed class LeavePolicy
{
    public const int SingletonId = 1;

    public int Id { get; set; } = SingletonId;
    public decimal DefaultAnnualDays { get; set; } = 10m;
    public decimal DefaultSickDays { get; set; } = 5m;
    public int AnnualMinNoticeDays { get; set; }

    /// <summary>Sick leave of this many days or more needs a file, such as a medical certificate. 0 means never.</summary>
    public decimal SickAttachmentThresholdDays { get; set; }

    public DateTime UpdatedAt { get; set; }

    public bool NeedsAttachment(LeaveType leaveType, decimal days)
    {
        return leaveType == LeaveType.Sick && SickAttachmentThresholdDays > 0 && days >= SickAttachmentThresholdDays;
    }
}
