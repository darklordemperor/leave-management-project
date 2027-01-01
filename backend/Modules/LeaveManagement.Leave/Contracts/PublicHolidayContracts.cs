namespace LeaveManagement.Leave.Contracts;

/// <summary>Request to create a public holiday.</summary>
public sealed record CreatePublicHolidayRequest(DateOnly Date, string Name);

/// <param name="Added">Holidays that are new.</param>
/// <param name="Skipped">Dates of the file that were holidays already, and keep their name.</param>
/// <param name="LeaveAdjusted">Leave requests that cost less now.</param>
public sealed record ImportPublicHolidaysResponse(int Added, int Skipped, int LeaveAdjusted = 0);

/// <summary>Public holiday entry excluded from working-day leave deductions and team limits.</summary>
/// <param name="Id">Identifier of the holiday.</param>
/// <param name="Date">The day.</param>
/// <param name="Name">Its name.</param>
/// <param name="CreatedAt">UTC time when HR added it.</param>
/// <param name="LeaveAdjusted">Leave requests that cost less now, only in the answer to adding it.</param>
public sealed record PublicHolidayResponse(Guid Id, DateOnly Date, string Name, DateTime CreatedAt, int LeaveAdjusted = 0);
