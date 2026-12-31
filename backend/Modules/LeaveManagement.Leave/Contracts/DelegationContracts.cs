namespace LeaveManagement.Leave.Contracts;

/// <summary>Request for a manager to delegate approval authority for a date window.</summary>
public sealed record CreateDelegationRequest(
    string DelegateUsername,
    DateOnly StartDate,
    DateOnly EndDate);

/// <summary>Active or scheduled manager approval delegation.</summary>
public sealed record ManagerDelegationResponse(
    Guid Id,
    Guid ManagerId,
    Guid DelegateManagerId,
    string DelegateUsername,
    DateOnly StartDate,
    DateOnly EndDate,
    DateTime CreatedAt);
