using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LeaveManagement.Leave;

internal sealed class DepartmentRepository(AppDbContext dbContext) : IDepartmentRepository
{
    public async Task<IReadOnlyList<string>> ListNamesAsync(CancellationToken cancellationToken)
    {
        return await dbContext.Departments
            .OrderBy(department => department.NameKey)
            .Select(department => department.Name)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<DepartmentResponse>> ListAsync(CancellationToken cancellationToken)
    {
        // Managers have an employee profile too, so these are all people
        var people = await dbContext.EmployeeProfiles
            .GroupBy(profile => profile.Department)
            .Select(group => new { Name = group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Name, group => group.Count, cancellationToken);
        return
        [
            .. (await dbContext.Departments.AsNoTracking().OrderBy(department => department.NameKey).ToListAsync(cancellationToken))
                .Select(department => new DepartmentResponse(
                    department.Id, department.Name, people.GetValueOrDefault(department.Name)))
        ];
    }

    public Task<bool> AnyAsync(CancellationToken cancellationToken) => dbContext.Departments.AnyAsync(cancellationToken);

    public Task<Department?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        return dbContext.Departments.SingleOrDefaultAsync(department => department.Id == id, cancellationToken);
    }

    public Task<string?> FindNameAsync(string nameKey, CancellationToken cancellationToken)
    {
        return dbContext.Departments
            .Where(department => department.NameKey == nameKey)
            .Select(department => department.Name)
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<string>> ListProfileNamesAsync(CancellationToken cancellationToken)
    {
        return await dbContext.EmployeeProfiles
            .Select(profile => profile.Department)
            .Distinct()
            .Order()
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> IsUsedAsync(string name, CancellationToken cancellationToken)
    {
        return await dbContext.EmployeeProfiles.AnyAsync(profile => profile.Department == name, cancellationToken)
               || await dbContext.BlockedPeriods.AnyAsync(period => period.Department == name, cancellationToken);
    }

    public async Task RenameAsync(string oldName, string newName, CancellationToken cancellationToken)
    {
        // In the order in which everybody locks profiles
        var employees = await dbContext.EmployeeProfiles
            .FromSql($"""SELECT * FROM leave."EmployeeProfiles" WHERE "Department" = {oldName} ORDER BY "UserId" FOR UPDATE""")
            .ToListAsync(cancellationToken);
        var managers = await dbContext.ManagerProfiles
            .FromSql($"""SELECT * FROM leave."ManagerProfiles" WHERE "Department" = {oldName} ORDER BY "UserId" FOR UPDATE""")
            .ToListAsync(cancellationToken);
        var periods = await dbContext.BlockedPeriods
            .Where(period => period.Department == oldName)
            .ToListAsync(cancellationToken);
        employees.ForEach(profile => profile.Department = newName);
        managers.ForEach(profile => profile.Department = newName);
        periods.ForEach(period => period.Department = newName);
    }

    public void Add(Department department) => dbContext.Departments.Add(department);

    public void Remove(Department department) => dbContext.Departments.Remove(department);

    public void AddActivityLog(ActivityLog activityLog) => dbContext.ActivityLogs.Add(activityLog);

    public async Task<bool> TrySaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
                                           {
                                               SqlState: PostgresErrorCodes.UniqueViolation
                                           })
        {
            return false;
        }
    }
}
