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

    /// <summary>Whether who joins during the year gets annual leave only for the months that are left.</summary>
    public bool ProrateFirstYear { get; set; } = true;

    /// <summary>
    /// Annual days for the year somebody joins. The month of joining counts, and the result is rounded up to half a day.
    /// </summary>
    public decimal AnnualDaysFrom(DateTime joinedAt)
    {
        return ProrateFirstYear
            ? Math.Ceiling(DefaultAnnualDays * (13 - joinedAt.Month) / 12m * 2m) / 2m
            : DefaultAnnualDays;
    }

    public DateTime UpdatedAt { get; set; }
}
