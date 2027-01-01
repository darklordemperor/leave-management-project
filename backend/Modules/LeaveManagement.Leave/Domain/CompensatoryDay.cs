namespace LeaveManagement.Leave.Domain;

/// <summary>What is left of the time off for one <see cref="OvertimeRequest"/>.</summary>
/// <param name="Id">The overtime request.</param>
/// <param name="ExpiresOn">The last day of leave it can pay for.</param>
/// <param name="DaysLeft">0 when leave uses all of it, which may still be cancelled.</param>
internal sealed record CompensatoryDay(Guid Id, DateOnly ExpiresOn, decimal DaysLeft);
