using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Data;

namespace LeaveManagement.Leave;

internal sealed class LeaveAttachmentService(
    ILeaveAttachmentRepository repository,
    ILeaveRequestRepository requests,
    ITransactionRunner transactions,
    IAttachmentStorage storage)
{
    private static readonly HashSet<string> AllowedContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/pdf",
        "image/png",
        "image/jpeg",
        "image/webp"
    };

    public async Task<(LeaveAttachmentResponse? Attachment, string? Error, int StatusCode)> UploadAsync(
        Guid leaveRequestId,
        Guid userId,
        IFormFile file,
        CancellationToken cancellationToken)
    {
        if (await requests.FindEmployeeIdAsync(leaveRequestId, cancellationToken) is not { } employeeId)
        {
            return (null, "Leave request not found", StatusCodes.Status404NotFound);
        }

        if (employeeId != userId)
        {
            return (null, "Forbidden", StatusCodes.Status403Forbidden);
        }

        if (file.Length is <= 0 or > LeaveAttachment.MaxSizeBytes)
        {
            return (null, $"File must be between 1 byte and {LeaveAttachment.MaxSizeBytes / (1024 * 1024)} MB.", StatusCodes.Status400BadRequest);
        }

        if (!AllowedContentTypes.Contains(file.ContentType))
        {
            return (null, "Only PDF, PNG, JPEG, and WebP files are allowed.", StatusCodes.Status400BadRequest);
        }

        var id = Guid.NewGuid();
        var storageKey = $"{id:N}.bin";
        await using (var input = file.OpenReadStream())
        {
            var header = new byte[12];
            var read = await input.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken);
            if (!HasValidMagicBytes(file.ContentType, header.AsSpan(0, read)))
            {
                return (null, "File content does not match its declared type.", StatusCodes.Status400BadRequest);
            }

            input.Position = 0;
            await storage.SaveAsync(storageKey, input, file.ContentType, cancellationToken);
        }

        var safeName = Path.GetFileName(file.FileName);
        if (safeName.Length > 255)
        {
            safeName = safeName[^255..];
        }

        var attachment = new LeaveAttachment
        {
            Id = id,
            LeaveRequestId = leaveRequestId,
            UploadedByUserId = userId,
            FileName = string.IsNullOrWhiteSpace(safeName) ? "attachment" : safeName,
            ContentType = file.ContentType,
            SizeBytes = file.Length,
            StorageKey = storageKey,
            CreatedAt = DateTime.UtcNow
        };

        try
        {
            repository.Add(attachment);
            await repository.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await storage.DeleteAsync(storageKey, CancellationToken.None);
            throw;
        }

        return (
            new LeaveAttachmentResponse(
                attachment.Id, leaveRequestId, attachment.FileName, attachment.ContentType, attachment.SizeBytes, attachment.CreatedAt),
            null,
            StatusCodes.Status200OK);
    }

    public async Task<(IReadOnlyList<LeaveAttachmentResponse>? Items, int StatusCode)> ListAsync(
        Guid leaveRequestId,
        Guid requesterId,
        UserRole role,
        CancellationToken cancellationToken)
    {
        var status = await CheckAccessAsync(leaveRequestId, requesterId, role, cancellationToken);
        return status == StatusCodes.Status200OK
            ? (await repository.ListAsync(leaveRequestId, cancellationToken), status)
            : (null, status);
    }

    public async Task<(Stream? Content, string? FileName, string? ContentType, int StatusCode)> GetFileAsync(
        Guid leaveRequestId,
        Guid attachmentId,
        Guid requesterId,
        UserRole role,
        CancellationToken cancellationToken)
    {
        var status = await CheckAccessAsync(leaveRequestId, requesterId, role, cancellationToken);
        if (status != StatusCodes.Status200OK)
        {
            return (null, null, null, status);
        }

        if (await repository.FindAsync(leaveRequestId, attachmentId, cancellationToken) is not { } attachment)
        {
            return (null, null, null, StatusCodes.Status404NotFound);
        }

        return await storage.OpenReadAsync(attachment.StorageKey, cancellationToken) is { } stream
            ? (stream, attachment.FileName, attachment.ContentType, status)
            : (null, null, null, StatusCodes.Status404NotFound);
    }

    public async Task<int> DeleteAsync(
        Guid leaveRequestId,
        Guid attachmentId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var (status, storageKey) = await transactions.RunAsync<(int, string?)>(async token =>
        {
            // With the lock nobody can approve the request while the file it needs is going away
            var request = await requests.LockLeaveRequestAsync(leaveRequestId, token);
            if (request is null)
            {
                return (StatusCodes.Status404NotFound, null);
            }

            if (request.EmployeeId != userId)
            {
                return (StatusCodes.Status403Forbidden, null);
            }

            if (request.Status != LeaveRequestStatus.Pending)
            {
                return (StatusCodes.Status409Conflict, null);
            }

            if (await repository.FindAsync(leaveRequestId, attachmentId, token) is not { } attachment)
            {
                return (StatusCodes.Status404NotFound, null);
            }

            repository.Remove(attachment);
            await repository.SaveChangesAsync(token);
            return (StatusCodes.Status200OK, attachment.StorageKey);
        }, cancellationToken);

        if (storageKey is not null)
        {
            await storage.DeleteAsync(storageKey, cancellationToken);
        }

        return status;
    }

    private async Task<int> CheckAccessAsync(
        Guid leaveRequestId,
        Guid requesterId,
        UserRole role,
        CancellationToken cancellationToken)
    {
        if (await requests.FindEmployeeIdAsync(leaveRequestId, cancellationToken) is not { } employeeId)
        {
            return StatusCodes.Status404NotFound;
        }

        return await CanAccessAsync(employeeId, requesterId, role, cancellationToken)
            ? StatusCodes.Status200OK
            : StatusCodes.Status403Forbidden;
    }

    private Task<bool> CanAccessAsync(
        Guid employeeId,
        Guid requesterId,
        UserRole role,
        CancellationToken cancellationToken)
    {
        return role switch
        {
            UserRole.HRAdmin => Task.FromResult(true),
            UserRole.Employee => Task.FromResult(employeeId == requesterId),
            UserRole.Manager => requests.IsManagerOfEmployeeAsync(requesterId, employeeId, cancellationToken),
            _ => Task.FromResult(false)
        };
    }

    private static bool HasValidMagicBytes(string contentType, ReadOnlySpan<byte> header)
    {
        return contentType.ToLowerInvariant() switch
        {
            "application/pdf" => header.Length >= 4 && header[0] == 0x25 && header[1] == 0x50 && header[2] == 0x44 && header[3] == 0x46,
            "image/png" => header.Length >= 4 && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47,
            "image/jpeg" => header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
            "image/webp" => header.Length >= 12
                            && header[0] == 0x52 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x46
                            && header[8] == 0x57 && header[9] == 0x45 && header[10] == 0x42 && header[11] == 0x50,
            _ => false
        };
    }
}
