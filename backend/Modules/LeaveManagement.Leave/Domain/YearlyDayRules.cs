namespace LeaveManagement.Leave.Domain;

/// <summary>More annual days for who works here long enough. The step with the most years that are reached counts.</summary>
/// <param name="Years">Full years of service on the first day of the leave year.</param>
/// <param name="ExtraDays">Days on top of the normal ones, and not on top of an earlier step.</param>
internal sealed record ServiceStep(int Years, decimal ExtraDays);

/// <summary>What changes the days of a year for one person. Only for years that start, never for balances that exist.</summary>
internal sealed record YearlyDayRules(IReadOnlyList<ServiceStep> ServiceSteps, bool ScaleByWorkingDays)
{
    public const int MaxSteps = 10;
    private const int FullWeek = 5;

    public static readonly YearlyDayRules None = new([], false);

    public decimal Annual(EmployeeProfile profile, int year, decimal days)
    {
        var firstDay = new DateOnly(year, 1, 1);
        var extraDays = ServiceSteps
            .Where(step => profile.ServiceStart.AddYears(step.Years) <= firstDay)
            .MaxBy(step => step.Years)?.ExtraDays ?? 0;
        return Scale(profile, days + extraDays);
    }

    public decimal Sick(EmployeeProfile profile, decimal days) => Scale(profile, days);

    /// <summary>Rounded up to half a day. Who works on more than five days does not get more.</summary>
    private decimal Scale(EmployeeProfile profile, decimal days)
    {
        var workingDays = Math.Min(WorkWeek.CountDays(profile.WorkingDays), FullWeek);
        return ScaleByWorkingDays ? Math.Ceiling(days * workingDays / FullWeek * 2m) / 2m : days;
    }
}
