using LeaveManagement.Leave.Domain;

namespace LeaveManagement.Leave;

internal interface IActivityArchiveRepository
{
    Task<DateTime?> FindOldestEntryBeforeAsync(DateTime before, CancellationToken cancellationToken);

    /// <summary>Only one instance archives at a time. Holds until the transaction ends.</summary>
    Task<bool> TryLockAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> ListActorsAsync(DateTime from, DateTime before, CancellationToken cancellationToken);

    /// <summary>Oldest first, one by one, so that a month does not have to fit into memory.</summary>
    IAsyncEnumerable<ActivityLog> ReadAsync(DateTime from, DateTime before, CancellationToken cancellationToken);

    Task<int> DeleteAsync(DateTime from, DateTime before, CancellationToken cancellationToken);

    Task<int> CountArchivesAsync(DateOnly month, CancellationToken cancellationToken);

    /// <summary>The newest month first.</summary>
    Task<IReadOnlyList<ActivityArchive>> ListArchivesAsync(CancellationToken cancellationToken);

    Task<ActivityArchive?> FindArchiveAsync(Guid id, CancellationToken cancellationToken);

    Task AddArchiveAsync(ActivityArchive archive, CancellationToken cancellationToken);
}
