using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Data;

namespace LeaveManagement.Leave;

/// <summary>The list of departments from which people choose.</summary>
internal sealed class DepartmentService(IDepartmentRepository repository, ITransactionRunner transactions) : IDepartmentDirectory
{
    public const string Exists = "This department exists already";
    public const string InUse = "This department still has people or days without leave";
    public static readonly string InvalidName = $"The name needs 1 to {Department.MaxNameLength} characters";

    public Task<IReadOnlyList<string>> ListNamesAsync(CancellationToken cancellationToken)
    {
        return repository.ListNamesAsync(cancellationToken);
    }

    public async Task<string?> ResolveAsync(string? name, CancellationToken cancellationToken)
    {
        if (await repository.FindNameAsync(Department.KeyOf(name), cancellationToken) is { } known)
        {
            return known;
        }

        return Department.Normalize(name) is { Length: > 0 and <= Department.MaxNameLength } any
               && !await repository.AnyAsync(cancellationToken)
            ? any
            : null;
    }

    public Task<IReadOnlyList<DepartmentResponse>> ListAsync(CancellationToken cancellationToken)
    {
        return repository.ListAsync(cancellationToken);
    }

    /// <summary>The first one starts the list, so the names that people have already come with it.</summary>
    public async Task<LeaveOperationResult> CreateAsync(Guid hrAdminUserId, string? input, CancellationToken cancellationToken)
    {
        var name = Department.Normalize(input);
        if (name.Length is 0 or > Department.MaxNameLength)
        {
            return new LeaveOperationResult(LeaveOperationStatus.BadRequest, InvalidName);
        }

        return await transactions.RunAsync(async token =>
        {
            if (!await repository.AnyAsync(token))
            {
                await TakeOverNamesAsync(name, token);
            }

            if (await repository.FindNameAsync(Department.KeyOf(name), token) is not null)
            {
                return LeaveOperationResult.Conflict(Exists);
            }

            Add(name);
            repository.AddActivityLog(ActivityLog.ForSettings(hrAdminUserId, $"HR admin added the department {name}."));
            return await repository.TrySaveAsync(token)
                ? LeaveOperationResult.Success()
                : LeaveOperationResult.Conflict(Exists);
        }, cancellationToken);

        // Two people may have written the same name differently, so all get one spelling
        async Task TakeOverNamesAsync(string first, CancellationToken token)
        {
            var names = new Dictionary<string, string> { [Department.KeyOf(first)] = first };
            foreach (var used in (await repository.ListProfileNamesAsync(token)).Where(used => Department.KeyOf(used).Length > 0))
            {
                if (names.TryAdd(Department.KeyOf(used), Department.Normalize(used)))
                {
                    Add(Department.Normalize(used));
                }

                if (names[Department.KeyOf(used)] is var same && same != used)
                {
                    await repository.RenameAsync(used, same, token);
                }
            }
        }

        void Add(string value) => repository.Add(new Department
        {
            Name = value,
            NameKey = Department.KeyOf(value),
            CreatedAt = DateTime.UtcNow
        });
    }

    /// <summary>Everybody in the department gets the new name.</summary>
    public async Task<LeaveOperationResult> RenameAsync(
        Guid hrAdminUserId,
        Guid id,
        string? input,
        CancellationToken cancellationToken)
    {
        var name = Department.Normalize(input);
        if (name.Length is 0 or > Department.MaxNameLength)
        {
            return new LeaveOperationResult(LeaveOperationStatus.BadRequest, InvalidName);
        }

        return await transactions.RunAsync(async token =>
        {
            if (await repository.FindAsync(id, token) is not { } department)
            {
                return LeaveOperationResult.NotFound();
            }

            if (department.Name == name)
            {
                return LeaveOperationResult.Success();
            }

            if (Department.KeyOf(name) != department.NameKey
                && await repository.FindNameAsync(Department.KeyOf(name), token) is not null)
            {
                return LeaveOperationResult.Conflict(Exists);
            }

            await repository.RenameAsync(department.Name, name, token);
            repository.AddActivityLog(ActivityLog.ForSettings(
                hrAdminUserId, $"HR admin renamed the department {department.Name} to {name}."));
            department.Name = name;
            department.NameKey = Department.KeyOf(name);
            return await repository.TrySaveAsync(token)
                ? LeaveOperationResult.Success()
                : LeaveOperationResult.Conflict(Exists);
        }, cancellationToken);
    }

    public Task<LeaveOperationResult> DeleteAsync(Guid hrAdminUserId, Guid id, CancellationToken cancellationToken)
    {
        return transactions.RunAsync(async token =>
        {
            if (await repository.FindAsync(id, token) is not { } department)
            {
                return LeaveOperationResult.NotFound();
            }

            if (await repository.IsUsedAsync(department.Name, token))
            {
                return LeaveOperationResult.Conflict(InUse);
            }

            repository.Remove(department);
            repository.AddActivityLog(ActivityLog.ForSettings(
                hrAdminUserId, $"HR admin deleted the department {department.Name}."));
            await repository.TrySaveAsync(token);
            return LeaveOperationResult.Success();
        }, cancellationToken);
    }
}
