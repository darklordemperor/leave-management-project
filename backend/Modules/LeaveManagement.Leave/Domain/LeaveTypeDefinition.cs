using LeaveManagement.Leave.Contracts;

namespace LeaveManagement.Leave.Domain;

/// <summary>The rules of a leave type. The table only has the types of HR: the built-in ones follow the leave policy.</summary>
internal sealed class LeaveTypeDefinition
{
    public const int MaxNameLength = 40;
    public const int MaxThaiNameLength = 100;

    /// <summary>In English. Requests have it as their leave type, so it never changes.</summary>
    public required string Name { get; init; }

    public required string ThaiName { get; set; }

    /// <summary>Null for a type without a balance. A type keeps its kind, or days given back would be wrong.</summary>
    public decimal? DefaultDays { get; set; }

    public int MinNoticeDays { get; set; }

    /// <summary>Leave of this many days or more needs a file. 0 means never.</summary>
    public decimal AttachmentThresholdDays { get; set; }

    public bool CountsForTeamLimit { get; set; } = true;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; init; }

    /// <summary>Only for annual and sick leave.</summary>
    public YearlyDayRules Rules { get; init; } = YearlyDayRules.None;

    public bool IsBuiltIn => Name is LeaveType.Annual or LeaveType.Sick or LeaveType.Personal or LeaveType.Compensatory;

    /// <summary>What a year that has not started will give somebody.</summary>
    public decimal DaysFor(EmployeeProfile profile, int year)
    {
        var days = DefaultDays ?? 0;
        return Name switch
        {
            LeaveType.Annual => Rules.Annual(profile, year, days),
            LeaveType.Sick => Rules.Sick(profile, days),
            _ => days
        };
    }

    public bool NeedsAttachment(decimal days) => AttachmentThresholdDays > 0 && days >= AttachmentThresholdDays;

    public static IReadOnlyList<LeaveTypeDefinition> BuiltIn(LeavePolicy policy) =>
    [
        new()
        {
            Name = LeaveType.Annual,
            ThaiName = "ลาพักร้อน",
            DefaultDays = policy.DefaultAnnualDays,
            Rules = policy.DayRules,
            MinNoticeDays = policy.AnnualMinNoticeDays
        },
        new()
        {
            Name = LeaveType.Sick,
            ThaiName = "ลาป่วย",
            DefaultDays = policy.DefaultSickDays,
            Rules = policy.DayRules,
            AttachmentThresholdDays = policy.SickAttachmentThresholdDays,
            // Nobody plans to be sick
            CountsForTeamLimit = false
        },
        new() { Name = LeaveType.Personal, ThaiName = "ลากิจ" },
        new() { Name = LeaveType.Compensatory, ThaiName = "ลาหยุดชดเชย" }
    ];
}
