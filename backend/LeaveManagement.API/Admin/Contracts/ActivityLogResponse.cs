namespace LeaveManagement.API.Admin.Contracts;

/// <summary>
/// Activity timeline item shown to HR admins.
/// </summary>
/// <param name="Id">Activity log identifier.</param>
/// <param name="Action">Activity action name.</param>
/// <param name="ActorUserId">User identifier of the actor.</param>
/// <param name="ActorUsername">Username of the actor.</param>
/// <param name="Message">Human-readable activity message.</param>
/// <param name="CreatedAt">UTC activity timestamp.</param>
/// <param name="LeaveRequestId">Related leave request identifier when available.</param>
public sealed record ActivityLogResponse(
    Guid Id,
    string Action,
    Guid ActorUserId,
    string ActorUsername,
    string Message,
    DateTime CreatedAt,
    Guid? LeaveRequestId);
