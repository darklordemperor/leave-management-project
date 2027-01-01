namespace LeaveManagement.Leave.Contracts;

/// <summary>What is left of a year that has not started. Its leave uses the days of that year.</summary>
/// <param name="Year">The year.</param>
/// <param name="AnnualDaysLeft">Default annual days without those already booked. Days that carry over come on top later.</param>
/// <param name="SickDaysLeft">Default sick days without those already booked.</param>
/// <param name="OtherDaysLeft">The same for the leave types that HR added, by name.</param>
public sealed record LeaveYearBalance(
    int Year,
    decimal AnnualDaysLeft,
    decimal SickDaysLeft,
    IReadOnlyDictionary<string, decimal> OtherDaysLeft);

/// <summary>What an employee can still ask for. It can change at any time, so the API checks every request again.</summary>
/// <param name="AnnualDaysLeft">Annual leave balance.</param>
/// <param name="SickDaysLeft">Sick leave balance.</param>
/// <param name="MaxAwayPerDay">How many people of the team may be away on the same day, or null for no limit.</param>
/// <param name="FullDays">Days of the period on which that many others are away already, never a free day of the employee or a public holiday. Sick leave is still possible.</param>
/// <param name="Holidays">Public holidays in the requested period that do not deduct leave days or count toward team limits.</param>
/// <param name="OtherDaysLeft">Balances of the active leave types that HR added, by name. Types without a balance are missing.</param>
/// <param name="BalanceYear">The year of these balances. The next one starts with the yearly rollover.</param>
/// <param name="UpcomingYears">The years after it, up to the end of the period.</param>
/// <param name="WorkingDays">The days of the week that leave costs, such as Monday.</param>
/// <param name="CarriedOverDaysLeft">How many of the annual days came from the year before. Leave uses them first.</param>
/// <param name="CarryOverExpiresOn">The last day on which those can be used, or null for the whole year.</param>
/// <param name="LastWorkingDay">There is no leave after it.</param>
public sealed record LeaveAvailabilityResponse(
    decimal AnnualDaysLeft,
    decimal SickDaysLeft,
    int? MaxAwayPerDay,
    IReadOnlyList<DateOnly> FullDays,
    IReadOnlyList<DateOnly>? Holidays = null,
    IReadOnlyDictionary<string, decimal>? OtherDaysLeft = null,
    int BalanceYear = 0,
    IReadOnlyList<LeaveYearBalance>? UpcomingYears = null,
    IReadOnlyList<string>? WorkingDays = null,
    decimal CarriedOverDaysLeft = 0,
    DateOnly? CarryOverExpiresOn = null,
    DateOnly? LastWorkingDay = null);
