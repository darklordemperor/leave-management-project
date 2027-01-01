using LeaveManagement.Leave.Contracts;

namespace LeaveManagement.Leave.Domain;

internal sealed class LeaveRequest
{
    /// <summary>For the reason of the employee and the one of the manager.</summary>
    public const int MaxReasonLength = 1000;

    public Guid Id { get; set; }
    public Guid EmployeeId { get; set; }
    /// <summary>The name of a <see cref="LeaveTypeDefinition"/>.</summary>
    public required string LeaveType { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public string Reason { get; set; } = string.Empty;
    public LeaveRequestStatus Status { get; set; } = LeaveRequestStatus.Pending;
    public string IdempotencyKey { get; set; } = string.Empty;
    public string? RejectionReason { get; set; }

    /// <summary>
    /// Set while an approved request waits for the manager to cancel it. It stays approved until then, so the employee
    /// counts as away.
    /// </summary>
    public DateTime? CancellationRequestedAt { get; set; }

    /// <summary>Why the employee no longer wants the leave.</summary>
    public string? CancellationReason { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    /// <summary>Changes with every update of the row, because PostgreSQL maintains it (xmin).</summary>
    public uint Version { get; set; }

    /// <summary>
    /// What the request took from the balance, and what it gives back. Saved, because older requests also paid for weekends.
    /// </summary>
    public required decimal Days { get; set; }

    /// <summary>
    /// The same days by the year whose balance paid for them, which is where they go back to. Empty when nothing was paid.
    /// </summary>
    public Dictionary<int, decimal> DaysByYear { get; set; } = [];

    /// <summary>The HR admin who entered the leave for the employee, which needs no approval then.</summary>
    public Guid? RecordedByUserId { get; set; }

    /// <summary>Full day, or Morning / Afternoon for single-day half-day requests.</summary>
    public HalfDayPart HalfDay { get; set; } = HalfDayPart.Full;

    public ICollection<ActivityLog> ActivityLogs { get; set; } = [];

    public void Charge(Dictionary<int, decimal> daysByYear)
    {
        DaysByYear = daysByYear;
        Days = daysByYear.Values.Sum();
    }

    /// <summary>A request without years was paid from the balance that is current.</summary>
    public IReadOnlyDictionary<int, decimal> ChargedDays(int balanceYear)
    {
        return DaysByYear.Count == 0 && Days > 0 ? new Dictionary<int, decimal> { [balanceYear] = Days } : DaysByYear;
    }

    /// <summary>
    /// What the leave costs too much since these days are holidays, by the year that paid. Nothing when the request was
    /// never charged for them, for example because the holiday was deleted and added again.
    /// </summary>
    /// <param name="added">The new holidays.</param>
    /// <param name="holidays">All holidays of the period, with the new ones.</param>
    /// <param name="balanceYear">The year of the current balance.</param>
    public Dictionary<int, decimal> DaysToReturn(
        IReadOnlyCollection<DateOnly> added,
        IReadOnlySet<DateOnly> holidays,
        int balanceYear)
    {
        var affected = added.Where(day => day >= StartDate && day <= EndDate && IsWorkingDay(day)).Order().ToList();
        // Requests from before weekends were free cost more than their working days, and keep that
        var tooMany = Days > CountWorkingDays(StartDate, EndDate, null, HalfDay)
            ? affected.Count
            : Days - CountWorkingDays(StartDate, EndDate, holidays, HalfDay);
        var charged = ChargedDays(balanceYear).ToDictionary();
        var result = new Dictionary<int, decimal>();
        foreach (var day in affected.TakeWhile(_ => tooMany > 0 && charged.Count > 0))
        {
            var year = charged.ContainsKey(day.Year) ? day.Year : charged.Keys.Max();
            var days = Math.Min(Math.Min(1, tooMany), charged[year]);
            tooMany -= days;
            charged[year] -= days;
            result[year] = result.GetValueOrDefault(year) + days;
        }

        return result;
    }

    /// <summary>The working days of each calendar year. Years without one are left out.</summary>
    public static Dictionary<int, decimal> CountWorkingDaysByYear(
        DateOnly startDate,
        DateOnly endDate,
        IReadOnlySet<DateOnly>? holidays = null,
        HalfDayPart halfDay = HalfDayPart.Full)
    {
        return Enumerable.Range(startDate.Year, endDate.Year - startDate.Year + 1)
            .Select(year => (Year: year, Days: CountWorkingDays(
                year == startDate.Year ? startDate : new DateOnly(year, 1, 1),
                year == endDate.Year ? endDate : new DateOnly(year, 12, 31),
                holidays,
                halfDay)))
            .Where(year => year.Days > 0)
            .ToDictionary(year => year.Year, year => year.Days);
    }

    /// <summary>Monday to Friday, excluding optional public holidays. Half-day requests on a working day cost 0.5 days.</summary>
    public static decimal CountWorkingDays(
        DateOnly startDate,
        DateOnly endDate,
        IReadOnlySet<DateOnly>? holidays = null,
        HalfDayPart halfDay = HalfDayPart.Full)
    {
        var (weeks, daysLeft) = Math.DivRem(endDate.DayNumber - startDate.DayNumber + 1, 7);
        var workingDays = weeks * 5 + Enumerable.Range(0, daysLeft)
            .Count(day => IsWorkingDay(startDate.AddDays(day)));

        if (holidays is not null && holidays.Count > 0)
        {
            var weekdayHolidays = holidays.Count(h => h >= startDate && h <= endDate && IsWorkingDay(h));
            workingDays = Math.Max(0, workingDays - weekdayHolidays);
        }

        if (halfDay != HalfDayPart.Full)
        {
            return workingDays > 0 ? 0.5m : 0m;
        }

        return workingDays;
    }

    public static bool IsWorkingDay(DateOnly day) => day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
}
