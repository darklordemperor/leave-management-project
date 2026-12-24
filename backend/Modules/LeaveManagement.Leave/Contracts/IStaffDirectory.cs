using LeaveManagement.Shared.Api;

namespace LeaveManagement.Leave.Contracts;

/// <summary>The profile of a manager or an employee. Only employees can have a manager.</summary>
public sealed record StaffMember(Guid UserId, string FirstName, string LastName, string Department, Guid? ManagerId);

public sealed record LeaveActivity(
    Guid Id,
    string Action,
    Guid ActorUserId,
    string Message,
    DateTime CreatedAt,
    Guid? LeaveRequestId);

/// <summary>What other modules may know about staff and their leave.</summary>
public interface IStaffDirectory
{
    Task<IReadOnlyList<StaffMember>> ListStaffAsync(CancellationToken cancellationToken);

    /// <summary>What happened to leave requests, newest first.</summary>
    Task<Page<LeaveActivity>> ListActivityAsync(PageRequest page, CancellationToken cancellationToken);
}
