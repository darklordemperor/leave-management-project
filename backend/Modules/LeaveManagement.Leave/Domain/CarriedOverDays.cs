namespace LeaveManagement.Leave.Domain;

/// <summary>How many of the days of a request came from the year before, and the year whose balance had them.</summary>
internal sealed record CarriedOverDays(int Year, decimal Days);
