namespace LeaveManagement.Leave.Domain;

/// <summary>Days on which somebody is away.</summary>
internal sealed record AwayPeriod(DateOnly StartDate, DateOnly EndDate)
{
    public bool Contains(DateOnly day) => StartDate <= day && day <= EndDate;
}

/// <summary>
/// Free days of the employee who asks and public holidays are never full. Who is on leave counts as away on every day of it.
/// </summary>
internal static class TeamCalendar
{
    /// <summary>The first day of a period on which the most people allowed are away already.</summary>
    public static DateOnly? FirstFullDay(
        IReadOnlyCollection<AwayPeriod> away,
        DateOnly startDate,
        DateOnly endDate,
        int maxAwayPerDay,
        IReadOnlySet<DateOnly>? holidays = null,
        int workingDays = WorkWeek.MondayToFriday)
    {
        // The number of people only grows on a day when somebody leaves, so the other days need no look. A period can be long.
        // Who leaves on a free day or holiday is missed from the next working day on
        return away
            .Select(period => period.StartDate)
            .Where(day => day > startDate)
            .Append(startDate)
            .Select(day => FirstWorkingDayFrom(day, endDate, holidays, workingDays))
            .Where(day => day.HasValue)
            .Select(day => day!.Value)
            .Distinct()
            .Order()
            .Where(day => away.Count(period => period.Contains(day)) >= maxAwayPerDay)
            .Select(day => (DateOnly?)day)
            .FirstOrDefault();
    }

    public static IReadOnlyList<DateOnly> FullDays(
        IReadOnlyCollection<AwayPeriod> away,
        DateOnly from,
        DateOnly to,
        int maxAwayPerDay,
        IReadOnlySet<DateOnly>? holidays = null,
        int workingDays = WorkWeek.MondayToFriday)
    {
        return
        [
            .. Enumerable.Range(0, to.DayNumber - from.DayNumber + 1)
                .Select(from.AddDays)
                .Where(day => WorkWeek.Contains(workingDays, day) && (holidays is null || !holidays.Contains(day)))
                .Where(day => away.Count(period => period.Contains(day)) >= maxAwayPerDay)
        ];
    }

    private static DateOnly? FirstWorkingDayFrom(
        DateOnly day,
        DateOnly limit,
        IReadOnlySet<DateOnly>? holidays,
        int workingDays)
    {
        var current = day;
        while (current <= limit)
        {
            if (WorkWeek.Contains(workingDays, current) && (holidays is null || !holidays.Contains(current)))
            {
                return current;
            }

            if (current == DateOnly.MaxValue)
            {
                return null;
            }

            current = current.AddDays(1);
        }

        return null;
    }
}
