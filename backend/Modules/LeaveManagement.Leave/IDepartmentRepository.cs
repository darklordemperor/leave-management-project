using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;

namespace LeaveManagement.Leave;

internal interface IDepartmentRepository
{
    Task<IReadOnlyList<string>> ListNamesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<DepartmentResponse>> ListAsync(CancellationToken cancellationToken);

    Task<bool> AnyAsync(CancellationToken cancellationToken);

    Task<Department?> FindAsync(Guid id, CancellationToken cancellationToken);

    Task<string?> FindNameAsync(string nameKey, CancellationToken cancellationToken);

    /// <summary>The different names in the profiles.</summary>
    Task<IReadOnlyList<string>> ListProfileNamesAsync(CancellationToken cancellationToken);

    /// <summary>Whether a profile or a period without leave has it.</summary>
    Task<bool> IsUsedAsync(string name, CancellationToken cancellationToken);

    /// <summary>Gives the profiles and the periods without leave the new name.</summary>
    Task RenameAsync(string oldName, string newName, CancellationToken cancellationToken);

    void Add(Department department);

    void Remove(Department department);

    void AddActivityLog(ActivityLog activityLog);

    /// <summary>Returns false when the name exists already.</summary>
    Task<bool> TrySaveAsync(CancellationToken cancellationToken);
}
