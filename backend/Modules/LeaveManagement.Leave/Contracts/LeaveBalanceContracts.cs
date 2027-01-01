namespace LeaveManagement.Leave.Contracts;

/// <summary>One change of a leave balance.</summary>
/// <param name="Id">Identifier of the change.</param>
/// <param name="CreatedAt">UTC time of the change.</param>
/// <param name="Year">The year whose days changed.</param>
/// <param name="LeaveType">Name of the leave type.</param>
/// <param name="Days">Days added, or taken when negative.</param>
/// <param name="DaysLeft">Days left after it, or null for a year that has not started.</param>
/// <param name="Reason">Opening, Entitlement, CarriedOver, LeaveTaken, LeaveReturned, HolidayReturned, or AdjustedByHr.</param>
/// <param name="ActorUsername">Who did it.</param>
/// <param name="LeaveRequestId">The leave request, when it is about one.</param>
public sealed record LeaveBalanceChangeResponse(
    Guid Id,
    DateTime CreatedAt,
    int Year,
    string LeaveType,
    decimal Days,
    decimal? DaysLeft,
    string Reason,
    string ActorUsername,
    Guid? LeaveRequestId);
