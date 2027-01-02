using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Leave;

internal sealed class ActivityArchiveRepository(AppDbContext dbContext) : IActivityArchiveRepository, IActivityRecorder
{
    private const long ArchiveLock = 7_201_002;

    public void AddSettingsChange(Guid hrAdminUserId, string message)
    {
        dbContext.ActivityLogs.Add(ActivityLog.ForSettings(hrAdminUserId, message));
    }

    public Task SaveSettingsChangeAsync(Guid hrAdminUserId, string message, CancellationToken cancellationToken)
    {
        AddSettingsChange(hrAdminUserId, message);
        return dbContext.SaveChangesAsync(cancellationToken);
    }

    public Task<DateTime?> FindOldestEntryBeforeAsync(DateTime before, CancellationToken cancellationToken)
    {
        return dbContext.ActivityLogs
            .Where(log => log.CreatedAt < before)
            .OrderBy(log => log.CreatedAt)
            .Select(log => (DateTime?)log.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<bool> TryLockAsync(CancellationToken cancellationToken)
    {
        return (await dbContext.Database
            .SqlQuery<bool>($"""SELECT pg_try_advisory_xact_lock({ArchiveLock}) AS "Value" """)
            .ToListAsync(cancellationToken)).Single();
    }

    public async Task<IReadOnlyList<Guid>> ListActorsAsync(
        DateTime from, DateTime before, CancellationToken cancellationToken)
    {
        return await Between(from, before).Select(log => log.ActorUserId).Distinct().ToListAsync(cancellationToken);
    }

    public IAsyncEnumerable<ActivityLog> ReadAsync(DateTime from, DateTime before, CancellationToken cancellationToken)
    {
        return Between(from, before).AsNoTracking()
            .OrderBy(log => log.CreatedAt)
            .ThenBy(log => log.Id)
            .AsAsyncEnumerable();
    }

    public Task<int> DeleteAsync(DateTime from, DateTime before, CancellationToken cancellationToken)
    {
        return Between(from, before).ExecuteDeleteAsync(cancellationToken);
    }

    public Task<int> CountArchivesAsync(DateOnly month, CancellationToken cancellationToken)
    {
        return dbContext.ActivityArchives.CountAsync(archive => archive.Month == month, cancellationToken);
    }

    public async Task<IReadOnlyList<ActivityArchive>> ListArchivesAsync(CancellationToken cancellationToken)
    {
        return await dbContext.ActivityArchives.AsNoTracking()
            .OrderByDescending(archive => archive.Month)
            .ThenByDescending(archive => archive.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public Task<ActivityArchive?> FindArchiveAsync(Guid id, CancellationToken cancellationToken)
    {
        return dbContext.ActivityArchives.AsNoTracking()
            .SingleOrDefaultAsync(archive => archive.Id == id, cancellationToken);
    }

    public Task AddArchiveAsync(ActivityArchive archive, CancellationToken cancellationToken)
    {
        dbContext.ActivityArchives.Add(archive);
        return dbContext.SaveChangesAsync(cancellationToken);
    }

    private IQueryable<ActivityLog> Between(DateTime from, DateTime before)
    {
        return dbContext.ActivityLogs.Where(log => log.CreatedAt >= from && log.CreatedAt < before);
    }
}
