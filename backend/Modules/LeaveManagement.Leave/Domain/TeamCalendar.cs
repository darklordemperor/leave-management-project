namespace LeaveManagement.Leave.Domain;

/// <summary>Days on which somebody is away.</summary>
internal sealed record AwayPeriod(DateOnly StartDate, DateOnly EndDate)
{
    public bool Contains(DateOnly day) => StartDate <= day && day <= EndDate;
}

/// <summary>Weekends are never full, because nobody works then.</summary>
internal static class TeamCalendar
{
    /// <summary>The first day of a period on which the most people allowed are away already.</summary>
    public static DateOnly? FirstFullDay(
        IReadOnlyCollection<AwayPeriod> away,
        DateOnly startDate,
        DateOnly endDate,
        int maxAwayPerDay)
    {
        // The number of people only grows on a day when somebody leaves, so the other days need no look. A period can be long.
        // Who leaves on a weekend is missed from Monday on
        return away
            .Select(period => period.StartDate)
            .Where(day => day > startDate)
            .Append(startDate)
            .Select(FirstWorkingDayFrom)
            .Where(day => day <= endDate)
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
        int maxAwayPerDay)
    {
        return
        [
            .. Enumerable.Range(0, to.DayNumber - from.DayNumber + 1)
                .Select(from.AddDays)
                .Where(LeaveRequest.IsWorkingDay)
                .Where(day => away.Count(period => period.Contains(day)) >= maxAwayPerDay)
        ];
    }

    // The last day that exists, 9999-12-31, is a Friday, so there is always a next Monday
    private static DateOnly FirstWorkingDayFrom(DateOnly day)
    {
        return day.DayOfWeek switch
        {
            DayOfWeek.Saturday => day.AddDays(2),
            DayOfWeek.Sunday => day.AddDays(1),
            _ => day
        };
    }
}
