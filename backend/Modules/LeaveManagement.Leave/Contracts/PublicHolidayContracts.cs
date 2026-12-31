namespace LeaveManagement.Leave.Contracts;

/// <summary>Request to create a public holiday.</summary>
public sealed record CreatePublicHolidayRequest(DateOnly Date, string Name);

/// <summary>Public holiday entry excluded from working-day leave deductions and team limits.</summary>
public sealed record PublicHolidayResponse(Guid Id, DateOnly Date, string Name, DateTime CreatedAt);
