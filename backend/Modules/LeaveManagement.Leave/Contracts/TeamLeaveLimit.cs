namespace LeaveManagement.Leave.Contracts;

/// <summary>How many people of a team may be away on the same day.</summary>
/// <param name="MaxAwayPerDay">1 to 1000, or null for no limit. Sick leave and weekends do not count.</param>
public sealed record TeamLeaveLimit(int? MaxAwayPerDay);
