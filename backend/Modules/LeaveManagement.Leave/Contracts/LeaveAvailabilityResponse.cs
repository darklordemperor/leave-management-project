namespace LeaveManagement.Leave.Contracts;

/// <summary>What an employee can still ask for. It can change at any time, so the API checks every request again.</summary>
/// <param name="AnnualDaysLeft">Annual leave balance.</param>
/// <param name="SickDaysLeft">Sick leave balance.</param>
/// <param name="MaxAwayPerDay">How many people of the team may be away on the same day, or null for no limit.</param>
/// <param name="FullDays">Days of the period on which that many others are away already, never a weekend or public holiday. Sick leave is still possible.</param>
/// <param name="Holidays">Public holidays in the requested period that do not deduct leave days or count toward team limits.</param>
/// <param name="OtherDaysLeft">Balances of the active leave types that HR added, by name. Types without a balance are missing.</param>
public sealed record LeaveAvailabilityResponse(
    decimal AnnualDaysLeft,
    decimal SickDaysLeft,
    int? MaxAwayPerDay,
    IReadOnlyList<DateOnly> FullDays,
    IReadOnlyList<DateOnly>? Holidays = null,
    IReadOnlyDictionary<string, decimal>? OtherDaysLeft = null);
