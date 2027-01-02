using System.Globalization;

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

    /// <summary>The month and day until which days of the year before can be used, such as 03-31. Null for the whole year.</summary>
    public string? CarryOverExpiry { get; set; }

    /// <summary>The first year of that rule, because nobody was warned about a date that is over already.</summary>
    public int CarryOverExpiresFrom { get; set; }

    /// <summary>How long after the leave its files are kept. 0 means always.</summary>
    public int AttachmentRetentionMonths { get; set; }

    /// <summary>How long notifications are kept. 0 means always.</summary>
    public int NotificationRetentionMonths { get; set; }

    /// <summary>How many whole months of the activity log stay in the list. Older ones go into files. 0 means all.</summary>
    public int ActivityLogRetentionMonths { get; set; }

    /// <summary>More annual days for long service, by years.</summary>
    public List<ServiceStep> ServiceSteps { get; set; } = [];

    /// <summary>Whether who works on fewer than five days of the week gets fewer annual and sick days.</summary>
    public bool ScaleByWorkingDays { get; set; }

    /// <summary>Leave of this many days or more needs HR too, after the manager. 0 means never.</summary>
    public decimal SecondApprovalDays { get; set; }

    /// <summary>How long after the approval the time off for overtime can be taken.</summary>
    public int CompensatoryDaysValidFor { get; set; } = 90;

    public YearlyDayRules DayRules => new(ServiceSteps, ScaleByWorkingDays);

    public bool NeedsSecondApproval(decimal days) => SecondApprovalDays > 0 && days >= SecondApprovalDays;

    /// <summary>The last day on which the days that a year got from the one before can be used.</summary>
    public DateOnly? CarryOverExpiresOn(int year)
    {
        return CarryOverExpiry is null || year < CarryOverExpiresFrom ? null : DayIn(year, CarryOverExpiry);
    }

    public void SetCarryOverExpiry(string? monthAndDay, DateOnly today)
    {
        if (monthAndDay == CarryOverExpiry)
        {
            return;
        }

        CarryOverExpiry = monthAndDay;
        CarryOverExpiresFrom = monthAndDay is not null && DayIn(today.Year, monthAndDay) <= today
            ? today.Year + 1
            : today.Year;
    }

    public static bool IsMonthAndDay(string text)
    {
        // A leap year, so 02-29 is fine
        return DateOnly.TryParseExact(
            $"2024-{text}", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
    }

    private static DateOnly DayIn(int year, string monthAndDay)
    {
        var day = DateOnly.ParseExact($"2024-{monthAndDay}", "yyyy-MM-dd", CultureInfo.InvariantCulture);
        return new DateOnly(year, day.Month, Math.Min(day.Day, DateTime.DaysInMonth(year, day.Month)));
    }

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
