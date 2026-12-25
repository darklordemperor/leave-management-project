namespace LeaveManagement.Leave.Contracts;

/// <summary>What an employee can still ask for. It can change at any time, so the API checks every request again.</summary>
/// <param name="AnnualDaysLeft">Annual leave balance.</param>
/// <param name="SickDaysLeft">Sick leave balance.</param>
/// <param name="MaxAwayPerDay">How many people of the team may be away on the same day, or null for no limit.</param>
/// <param name="FullDays">Days of the period on which that many others are away already, never a weekend. Sick leave is still possible.</param>
public sealed record LeaveAvailabilityResponse(
    int AnnualDaysLeft,
    int SickDaysLeft,
    int? MaxAwayPerDay,
    IReadOnlyList<DateOnly> FullDays);
