namespace LeaveManagement.Leave.Contracts;

/// <summary>
/// Request body for asking the manager to cancel approved leave.
/// </summary>
/// <param name="Reason">Why, in at most 1000 characters. The manager reads it.</param>
public sealed record RequestCancellationRequest(string Reason);
