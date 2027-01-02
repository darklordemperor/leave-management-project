using System.IO.Compression;
using System.Text.Encodings.Web;
using System.Text.Json;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Domain;

namespace LeaveManagement.Leave;

/// <summary>Writes what the system knows about a person into a ZIP file, for that person.</summary>
internal sealed class PersonalDataService(
    IPersonalDataRepository repository,
    IUserDirectory users,
    IAttachmentStorage storage)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        // Thai stays readable. Nobody puts the files into a web page
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>
    /// The ZIP file, which is deleted when the stream is closed. It goes through the disk, because files of a person can
    /// have many megabytes, and ZipArchive writes to a response synchronously at the end of an entry.
    /// </summary>
    public async Task<Stream> CreateAsync(Guid userId, CancellationToken cancellationToken)
    {
        var file = new FileStream(
            Path.Combine(Path.GetTempPath(), $"my-data-{Guid.NewGuid():N}.zip"),
            new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.ReadWrite,
                Share = FileShare.None,
                Options = FileOptions.Asynchronous | FileOptions.DeleteOnClose
            });
        try
        {
            await WriteAsync(file, userId, cancellationToken);
            file.Position = 0;
            return file;
        }
        catch
        {
            await file.DisposeAsync();
            throw;
        }
    }

    private async Task WriteAsync(Stream output, Guid userId, CancellationToken cancellationToken)
    {
        var user = await users.FindUserAsync(userId, cancellationToken)
                   ?? throw new InvalidOperationException($"User {userId} does not exist.");
        var data = await repository.ReadAsync(userId, cancellationToken);
        await using var zip = await ZipArchive.CreateAsync(
            output, ZipArchiveMode.Create, leaveOpen: true, entryNameEncoding: null, cancellationToken);

        await AddAsync("profile.json", new
        {
            user.Username,
            Role = user.Role.ToString(),
            user.CreatedAt,
            data.Profile?.FirstName,
            data.Profile?.LastName,
            data.Profile?.Department,
            WorkingDays = data.Profile is { } working ? WorkWeek.ToNames(working.WorkingDays) : null,
            data.Profile?.EmployedSince,
            data.Profile?.LastWorkingDay,
            Balances = data.Profile is not { } profile
                ? null
                : new
                {
                    Year = profile.BalanceYear,
                    Annual = profile.AnnualLeaveBalance,
                    Sick = profile.SickLeaveBalance,
                    Compensatory = profile.CompensatoryDays.Sum(day => day.DaysLeft),
                    Others = profile.OtherLeaveBalances
                }
        });
        await AddAsync("leave-requests.json", data.LeaveRequests.Select(request => new
        {
            request.Id,
            request.LeaveType,
            request.StartDate,
            request.EndDate,
            HalfDay = request.HalfDay.ToString(),
            request.Days,
            request.Reason,
            Status = request.Status.ToString(),
            request.RejectionReason,
            request.CancellationReason,
            EnteredByHr = request.RecordedByUserId is not null,
            request.CreatedAt,
            request.UpdatedAt
        }));
        await AddAsync("balance-history.json", data.BalanceChanges.Select(change => new
        {
            change.CreatedAt,
            change.Year,
            change.LeaveType,
            change.Days,
            change.DaysLeft,
            Reason = change.Reason.ToString(),
            change.LeaveRequestId
        }));
        await AddAsync("overtime.json", data.Overtime.Select(request => new
        {
            request.WorkedOn,
            request.Days,
            request.Reason,
            Status = request.Status.ToString(),
            request.RejectionReason,
            request.ExpiresOn,
            request.CreatedAt
        }));
        await AddAsync("comments.json", data.Comments.Select(comment => new
        {
            comment.LeaveRequestId,
            WrittenByYou = comment.AuthorUserId == userId,
            comment.Text,
            comment.CreatedAt
        }));
        await AddAsync("drafts.json", data.Drafts.Select(draft => new
        {
            draft.LeaveType,
            draft.StartDate,
            draft.EndDate,
            HalfDay = draft.HalfDay.ToString(),
            draft.Reason,
            draft.UpdatedAt
        }));
        foreach (var attachment in data.Attachments)
        {
            // The id in front, because two files of a request can have the same name
            await using var file = await storage.OpenReadAsync(attachment.StorageKey, cancellationToken);
            if (file is not null)
            {
                var entry = zip.CreateEntry(
                    $"files/{attachment.LeaveRequestId}/{attachment.Id.ToString()[..8]}-{SafeName(attachment.FileName)}",
                    // PDFs and pictures are compressed already
                    CompressionLevel.NoCompression);
                await using var target = await entry.OpenAsync(cancellationToken);
                await file.CopyToAsync(target, cancellationToken);
            }
        }

        async Task AddAsync(string name, object content)
        {
            await using var target = await zip.CreateEntry(name).OpenAsync(cancellationToken);
            await JsonSerializer.SerializeAsync(target, content, JsonOptions, cancellationToken);
        }
    }

    /// <summary>Without characters that a program could take for a folder, or Windows refuses.</summary>
    private static string SafeName(string name)
    {
        return string.Concat(name.Select(letter => char.IsControl(letter) || "\\/:*?\"<>|".Contains(letter) ? '_' : letter));
    }
}
