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

/// <summary>Record of a completed yearly rollover.</summary>
public sealed record YearlyRolloverResponse(
    Guid Id,
    int Year,
    decimal AnnualEntitlement,
    decimal SickEntitlement,
    decimal MaxCarryOverDays,
    int EmployeesUpdated,
    DateTime ExecutedAt);
