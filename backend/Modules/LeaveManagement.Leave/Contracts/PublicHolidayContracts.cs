namespace LeaveManagement.Leave.Contracts;

/// <summary>Request to create a public holiday.</summary>
public sealed record CreatePublicHolidayRequest(DateOnly Date, string Name);

/// <param name="Added">Holidays that are new.</param>
/// <param name="Skipped">Dates of the file that were holidays already, and keep their name.</param>
public sealed record ImportPublicHolidaysResponse(int Added, int Skipped);

/// <summary>Public holiday entry excluded from working-day leave deductions and team limits.</summary>
public sealed record PublicHolidayResponse(Guid Id, DateOnly Date, string Name, DateTime CreatedAt);
