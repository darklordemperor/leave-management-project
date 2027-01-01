namespace LeaveManagement.Leave.Contracts;

/// <summary>A single leave entry displayed on the team calendar.</summary>
public sealed record TeamCalendarEntry(
    Guid Id,
    Guid EmployeeId,
    string EmployeeName,
    string LeaveType,
    DateOnly StartDate,
    DateOnly EndDate,
    decimal Days,
    string HalfDay,
    string Status)
{
    /// <summary>The leave type of a colleague, whose real one only managers and HR admins see.</summary>
    public const string Away = "Away";
}

/// <summary>Team leave entries and public holidays for a date window.</summary>
public sealed record TeamCalendarResponse(
    IReadOnlyList<TeamCalendarEntry> Entries,
    IReadOnlyList<PublicHolidayResponse> Holidays);

/// <summary>Request to run yearly leave accrual rollover with carry-over cap.</summary>
public sealed record RunRolloverRequest(
    int Year,
    decimal AnnualEntitlement = 10m,
    decimal SickEntitlement = 5m,
    decimal MaxCarryOverDays = 5m);

/// <summary>What a rollover would do to one person.</summary>
/// <param name="UserId">The employee or manager.</param>
/// <param name="Name">First and last name.</param>
/// <param name="Department">Department.</param>
/// <param name="AnnualDaysNow">Annual days left of the year that ends.</param>
/// <param name="CarriedOverDays">How many of them move to the new year.</param>
/// <param name="LostDays">How many are more than the cap.</param>
/// <param name="AnnualDaysBooked">Annual days that requests already took from the new year.</param>
/// <param name="NewAnnualDays">Annual days after the rollover. Less than 0 in a conflict.</param>
/// <param name="NewSickDays">Sick days after the rollover. Less than 0 in a conflict.</param>
/// <param name="Conflicts">Leave types of which more is booked than the new year gets. Then nobody can be rolled over.</param>
/// <param name="AnnualEntitlement">Annual days of the new year, with years of service and working days.</param>
/// <param name="SickEntitlement">Sick days of the new year, with working days.</param>
public sealed record RolloverPreviewRow(
    Guid UserId,
    string Name,
    string Department,
    decimal AnnualDaysNow,
    decimal CarriedOverDays,
    decimal LostDays,
    decimal AnnualDaysBooked,
    decimal NewAnnualDays,
    decimal NewSickDays,
    IReadOnlyList<string> Conflicts,
    decimal AnnualEntitlement,
    decimal SickEntitlement);

/// <param name="Year">The new year.</param>
/// <param name="AlreadyCompleted">Whether the year was started before, so that the rollover would change nothing.</param>
/// <param name="People">Conflicts first, then by name.</param>
public sealed record RolloverPreviewResponse(int Year, bool AlreadyCompleted, IReadOnlyList<RolloverPreviewRow> People);

/// <summary>Record of a completed yearly rollover.</summary>
public sealed record YearlyRolloverResponse(
    Guid Id,
    int Year,
    decimal AnnualEntitlement,
    decimal SickEntitlement,
    decimal MaxCarryOverDays,
    int EmployeesUpdated,
    DateTime ExecutedAt);
