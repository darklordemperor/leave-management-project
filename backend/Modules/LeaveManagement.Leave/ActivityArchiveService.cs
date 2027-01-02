using System.Globalization;
using System.IO.Compression;
using System.Text;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Api;
using LeaveManagement.Shared.Data;

namespace LeaveManagement.Leave;

/// <summary>Moves old months of the activity log into files, next to the attachments.</summary>
internal sealed class ActivityArchiveService(
    IActivityArchiveRepository repository,
    ITransactionRunner transactions,
    IAttachmentStorage storage,
    IUserDirectory users,
    ILogger<ActivityArchiveService> logger)
{
    /// <summary>Only whole months, so that no month is in two files.</summary>
    public async Task ArchiveAsync(DateTime now, int keepMonths, CancellationToken cancellationToken)
    {
        var before = MonthOf(now).AddMonths(-keepMonths);
        while (await repository.FindOldestEntryBeforeAsync(before, cancellationToken) is { } oldest)
        {
            var archive = await ArchiveMonthAsync(MonthOf(oldest), now, cancellationToken);
            if (archive is null)
            {
                return;
            }

            logger.LogInformation("Archived {Count} entries of the activity log of {Month}.", archive.Entries, archive.Month);
        }
    }

    public async Task<IReadOnlyList<ActivityArchiveResponse>> ListAsync(CancellationToken cancellationToken)
    {
        return [.. (await repository.ListArchivesAsync(cancellationToken))
            .Select(archive => new ActivityArchiveResponse(archive.Id, archive.Month, archive.Entries, archive.CreatedAt))];
    }

    /// <summary>The text of the file, or null when there is none.</summary>
    public async Task<(Stream Content, string FileName)?> OpenAsync(Guid id, CancellationToken cancellationToken)
    {
        if (await repository.FindArchiveAsync(id, cancellationToken) is not { } archive
            || await storage.OpenReadAsync(archive.StorageKey, cancellationToken) is not { } file)
        {
            return null;
        }

        return (new GZipStream(file, CompressionMode.Decompress),
            string.Create(CultureInfo.InvariantCulture, $"activity-log-{archive.Month:yyyy-MM}.csv"));
    }

    /// <summary>
    /// Writes the file from inside of the transaction: the entries may only go when it is there. When the transaction fails
    /// afterwards, the next attempt replaces the file. Null when another instance is at it.
    /// </summary>
    private Task<ActivityArchive?> ArchiveMonthAsync(DateTime from, DateTime now, CancellationToken cancellationToken)
    {
        var before = from.AddMonths(1);
        var month = DateOnly.FromDateTime(from);
        return transactions.RunAsync(async token =>
        {
            if (!await repository.TryLockAsync(token))
            {
                return null;
            }

            // Another number when the month has one already, which must not be replaced
            var number = await repository.CountArchivesAsync(month, token) + 1;
            var key = string.Create(CultureInfo.InvariantCulture, $"activity-log-{month:yyyy-MM}-{number}.csv.gz");
            using var file = new MemoryStream();
            var entries = await WriteAsync(file, from, before, token);
            if (entries == 0)
            {
                // Another instance was faster
                return null;
            }

            file.Position = 0;
            await storage.SaveAsync(key, file, "application/gzip", token);
            if (await repository.DeleteAsync(from, before, token) is var deleted && deleted != entries)
            {
                throw new InvalidOperationException($"The file has {entries} entries, but the month {deleted}.");
            }

            var archive = new ActivityArchive
            {
                Id = Guid.CreateVersion7(),
                Month = month,
                Entries = entries,
                StorageKey = key,
                CreatedAt = now
            };
            await repository.AddArchiveAsync(archive, token);
            return archive;
        }, cancellationToken);
    }

    private async Task<int> WriteAsync(Stream output, DateTime from, DateTime before, CancellationToken cancellationToken)
    {
        var usernames = await users.GetUsernamesAsync(
            await repository.ListActorsAsync(from, before, cancellationToken), cancellationToken);
        await using var compressed = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true);
        await using var writer = new StreamWriter(compressed, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        await writer.WriteLineAsync("Id,CreatedAtUtc,ActorUserId,ActorUsername,Action,Message,LeaveRequestId");

        var entries = 0;
        await foreach (var log in repository.ReadAsync(from, before, cancellationToken))
        {
            await writer.WriteLineAsync(string.Join(',', new[]
            {
                log.Id.ToString(),
                log.CreatedAt.ToString("O", CultureInfo.InvariantCulture),
                log.ActorUserId.ToString(),
                usernames.GetValueOrDefault(log.ActorUserId, "unknown"),
                log.Action.ToString(),
                log.Message,
                log.LeaveRequestId?.ToString() ?? string.Empty
            }.Select(CsvField.Of)));
            entries++;
        }

        return entries;
    }

    private static DateTime MonthOf(DateTime time) => new(time.Year, time.Month, 1, 0, 0, 0, DateTimeKind.Utc);
}
