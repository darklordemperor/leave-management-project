namespace LeaveManagement.Leave.Contracts;

/// <summary>A month of the activity log that is in a file now, and no longer in the list.</summary>
/// <param name="Id">For the download.</param>
/// <param name="Month">First day of the month.</param>
/// <param name="Entries">Number of entries.</param>
/// <param name="CreatedAt">When it was archived.</param>
public sealed record ActivityArchiveResponse(Guid Id, DateOnly Month, int Entries, DateTime CreatedAt);
