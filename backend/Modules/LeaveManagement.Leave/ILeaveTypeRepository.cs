using LeaveManagement.Leave.Domain;

namespace LeaveManagement.Leave;

internal interface ILeaveTypeRepository
{
    /// <summary>The built-in types with the rules of the leave policy, and then those of HR, oldest first.</summary>
    Task<IReadOnlyList<LeaveTypeDefinition>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Ignores upper and lower case.</summary>
    Task<LeaveTypeDefinition?> FindAsync(string? name, CancellationToken cancellationToken);

    /// <summary>A type of HR, to change it.</summary>
    Task<LeaveTypeDefinition?> FindForUpdateAsync(string name, CancellationToken cancellationToken);

    /// <summary>Everybody, by user id like every other lock of profiles.</summary>
    Task<IReadOnlyList<EmployeeProfile>> LockAllProfilesAsync(CancellationToken cancellationToken);

    void Add(LeaveTypeDefinition leaveType);

    void AddActivityLog(ActivityLog activityLog);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
