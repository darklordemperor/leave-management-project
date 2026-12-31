using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Leave;

internal sealed class LeavePhase3Service(
    AppDbContext dbContext,
    IUserDirectory users,
    ILeaveRequestRepository leaveRepo,
    TeamService teamService,
    IConfiguration configuration)
{
    private static readonly HashSet<string> AllowedContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/pdf",
        "image/png",
        "image/jpeg",
        "image/webp"
    };

    private string AttachmentsRoot =>
        configuration["ATTACHMENTS_DIR"] ?? Path.Combine(Path.GetTempPath(), "leave-management-attachments");

    public async Task<(LeaveAttachmentResponse? Attachment, string? Error, int StatusCode)> UploadAttachmentAsync(
        Guid leaveRequestId,
        Guid userId,
        IFormFile file,
        CancellationToken cancellationToken)
    {
        var request = await dbContext.LeaveRequests.AsNoTracking()
            .SingleOrDefaultAsync(r => r.Id == leaveRequestId, cancellationToken);
        if (request is null)
        {
            return (null, "Leave request not found", StatusCodes.Status404NotFound);
        }

        if (request.EmployeeId != userId)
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

        Directory.CreateDirectory(AttachmentsRoot);
        var attachmentId = Guid.NewGuid();
        var storageKey = $"{attachmentId:N}.bin";
        var fullPath = Path.Combine(AttachmentsRoot, storageKey);

        await using (var input = file.OpenReadStream())
        {
            var header = new byte[12];
            var read = await input.ReadAsync(header, cancellationToken);
            if (!HasValidMagicBytes(file.ContentType, header.AsSpan(0, read)))
            {
                return (null, "File content does not match its declared type.", StatusCodes.Status400BadRequest);
            }

            input.Position = 0;
            await using var output = File.Create(fullPath);
            await input.CopyToAsync(output, cancellationToken);
        }

        var safeName = Path.GetFileName(file.FileName);
        if (safeName.Length > 255)
        {
            safeName = safeName[^255..];
        }

        var entity = new LeaveAttachment
        {
            Id = attachmentId,
            LeaveRequestId = leaveRequestId,
            UploadedByUserId = userId,
            FileName = string.IsNullOrWhiteSpace(safeName) ? "attachment" : safeName,
            ContentType = file.ContentType,
            SizeBytes = file.Length,
            StorageKey = storageKey,
            CreatedAt = DateTime.UtcNow
        };

        dbContext.LeaveAttachments.Add(entity);
        await dbContext.SaveChangesAsync(cancellationToken);

        return (ToResponse(entity), null, StatusCodes.Status200OK);
    }

    public async Task<(IReadOnlyList<LeaveAttachmentResponse>? Items, int StatusCode)> ListAttachmentsAsync(
        Guid leaveRequestId,
        Guid requesterId,
        UserRole role,
        CancellationToken cancellationToken)
    {
        var request = await dbContext.LeaveRequests.AsNoTracking()
            .SingleOrDefaultAsync(r => r.Id == leaveRequestId, cancellationToken);
        if (request is null)
        {
            return (null, StatusCodes.Status404NotFound);
        }

        if (!await CanAccessRequestAsync(request.EmployeeId, requesterId, role, cancellationToken))
        {
            return (null, StatusCodes.Status403Forbidden);
        }

        var items = await dbContext.LeaveAttachments.AsNoTracking()
            .Where(a => a.LeaveRequestId == leaveRequestId)
            .OrderByDescending(a => a.CreatedAt)
            .Select(a => new LeaveAttachmentResponse(a.Id, a.LeaveRequestId, a.FileName, a.ContentType, a.SizeBytes, a.CreatedAt))
            .ToListAsync(cancellationToken);

        return (items, StatusCodes.Status200OK);
    }

    public async Task<(string? Path, string? FileName, string? ContentType, int StatusCode)> GetAttachmentFileAsync(
        Guid leaveRequestId,
        Guid attachmentId,
        Guid requesterId,
        UserRole role,
        CancellationToken cancellationToken)
    {
        var request = await dbContext.LeaveRequests.AsNoTracking()
            .SingleOrDefaultAsync(r => r.Id == leaveRequestId, cancellationToken);
        if (request is null)
        {
            return (null, null, null, StatusCodes.Status404NotFound);
        }

        if (!await CanAccessRequestAsync(request.EmployeeId, requesterId, role, cancellationToken))
        {
            return (null, null, null, StatusCodes.Status403Forbidden);
        }

        var attachment = await dbContext.LeaveAttachments.AsNoTracking()
            .SingleOrDefaultAsync(a => a.Id == attachmentId && a.LeaveRequestId == leaveRequestId, cancellationToken);
        if (attachment is null)
        {
            return (null, null, null, StatusCodes.Status404NotFound);
        }

        var fullPath = Path.Combine(AttachmentsRoot, attachment.StorageKey);
        if (!File.Exists(fullPath))
        {
            return (null, null, null, StatusCodes.Status404NotFound);
        }

        return (fullPath, attachment.FileName, attachment.ContentType, StatusCodes.Status200OK);
    }

    public async Task<int> DeleteAttachmentAsync(
        Guid leaveRequestId,
        Guid attachmentId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var request = await dbContext.LeaveRequests.AsNoTracking()
            .SingleOrDefaultAsync(r => r.Id == leaveRequestId, cancellationToken);
        if (request is null)
        {
            return StatusCodes.Status404NotFound;
        }

        if (request.EmployeeId != userId)
        {
            return StatusCodes.Status403Forbidden;
        }

        if (request.Status != LeaveRequestStatus.Pending)
        {
            return StatusCodes.Status409Conflict;
        }

        var attachment = await dbContext.LeaveAttachments
            .SingleOrDefaultAsync(a => a.Id == attachmentId && a.LeaveRequestId == leaveRequestId, cancellationToken);
        if (attachment is null)
        {
            return StatusCodes.Status404NotFound;
        }

        dbContext.LeaveAttachments.Remove(attachment);
        await dbContext.SaveChangesAsync(cancellationToken);

        var fullPath = Path.Combine(AttachmentsRoot, attachment.StorageKey);
        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }

        return StatusCodes.Status200OK;
    }

    public async Task<IReadOnlyList<ManagerDelegationResponse>> ListDelegationsAsync(
        Guid managerId,
        CancellationToken cancellationToken)
    {
        var rows = await dbContext.ManagerDelegations.AsNoTracking()
            .Where(d => d.ManagerId == managerId)
            .OrderByDescending(d => d.StartDate)
            .ToListAsync(cancellationToken);
        var delegateIds = rows.Select(r => r.DelegateManagerId).Distinct().ToArray();
        var names = await users.GetUsernamesAsync(delegateIds, cancellationToken);
        return
        [
            .. rows.Select(r => new ManagerDelegationResponse(
                r.Id,
                r.ManagerId,
                r.DelegateManagerId,
                names.GetValueOrDefault(r.DelegateManagerId, "unknown"),
                r.StartDate,
                r.EndDate,
                r.CreatedAt))
        ];
    }

    public async Task<(ManagerDelegationResponse? Delegation, string? Error)> CreateDelegationAsync(
        Guid managerId,
        CreateDelegationRequest request,
        CancellationToken cancellationToken)
    {
        if (request.EndDate < request.StartDate)
        {
            return (null, "End date must be on or after start date.");
        }

        var delegateUser = await users.FindManagerByUsernameAsync(request.DelegateUsername.Trim(), cancellationToken);
        if (delegateUser is null)
        {
            return (null, "Delegate manager username was not found.");
        }

        if (delegateUser.Id == managerId)
        {
            return (null, "You cannot delegate approval authority to yourself.");
        }

        var entity = new ManagerDelegation
        {
            Id = Guid.NewGuid(),
            ManagerId = managerId,
            DelegateManagerId = delegateUser.Id,
            StartDate = request.StartDate,
            EndDate = request.EndDate,
            CreatedAt = DateTime.UtcNow
        };

        dbContext.ManagerDelegations.Add(entity);
        await dbContext.SaveChangesAsync(cancellationToken);

        return (new ManagerDelegationResponse(
            entity.Id,
            entity.ManagerId,
            entity.DelegateManagerId,
            delegateUser.Username,
            entity.StartDate,
            entity.EndDate,
            entity.CreatedAt), null);
    }

    public async Task<bool> DeleteDelegationAsync(Guid managerId, Guid delegationId, CancellationToken cancellationToken)
    {
        return await dbContext.ManagerDelegations
            .Where(d => d.Id == delegationId && d.ManagerId == managerId)
            .ExecuteDeleteAsync(cancellationToken) == 1;
    }

    public async Task<LeavePolicyResponse> GetPolicyAsync(CancellationToken cancellationToken)
    {
        var policy = await dbContext.LeavePolicies.AsNoTracking()
            .SingleOrDefaultAsync(p => p.Id == LeavePolicy.SingletonId, cancellationToken);
        return policy is null
            ? new LeavePolicyResponse(10m, 5m, 0, 0m, DateTime.UtcNow)
            : new LeavePolicyResponse(
                policy.DefaultAnnualDays,
                policy.DefaultSickDays,
                policy.AnnualMinNoticeDays,
                policy.SickAttachmentThresholdDays,
                policy.UpdatedAt);
    }

    public async Task<LeavePolicyResponse> UpdatePolicyAsync(
        UpdateLeavePolicyRequest request,
        CancellationToken cancellationToken)
    {
        var policy = await dbContext.LeavePolicies
            .SingleOrDefaultAsync(p => p.Id == LeavePolicy.SingletonId, cancellationToken);
        var now = DateTime.UtcNow;
        if (policy is null)
        {
            policy = new LeavePolicy { Id = LeavePolicy.SingletonId };
            dbContext.LeavePolicies.Add(policy);
        }

        policy.DefaultAnnualDays = request.DefaultAnnualDays;
        policy.DefaultSickDays = request.DefaultSickDays;
        policy.AnnualMinNoticeDays = request.AnnualMinNoticeDays;
        policy.SickAttachmentThresholdDays = request.SickAttachmentThresholdDays;
        policy.UpdatedAt = now;
        await dbContext.SaveChangesAsync(cancellationToken);

        return new LeavePolicyResponse(
            policy.DefaultAnnualDays,
            policy.DefaultSickDays,
            policy.AnnualMinNoticeDays,
            policy.SickAttachmentThresholdDays,
            policy.UpdatedAt);
    }

    public async Task<CalendarFeedTokenResponse> GetOrCreateFeedTokenAsync(
        Guid userId,
        bool rotate,
        CancellationToken cancellationToken)
    {
        var existing = await dbContext.CalendarFeedTokens
            .SingleOrDefaultAsync(t => t.UserId == userId, cancellationToken);
        if (existing is null)
        {
            existing = new CalendarFeedToken
            {
                UserId = userId,
                Token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)),
                UpdatedAt = DateTime.UtcNow
            };
            dbContext.CalendarFeedTokens.Add(existing);
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        else if (rotate)
        {
            existing.Token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
            existing.UpdatedAt = DateTime.UtcNow;
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return new CalendarFeedTokenResponse(existing.Token, $"/api/team/calendar.ics?token={existing.Token}");
    }

    public async Task<string?> BuildIcalFeedAsync(string token, CancellationToken cancellationToken)
    {
        var feedToken = await dbContext.CalendarFeedTokens.AsNoTracking()
            .SingleOrDefaultAsync(t => t.Token == token, cancellationToken);
        if (feedToken is null)
        {
            return null;
        }

        var user = await users.FindUserAsync(feedToken.UserId, cancellationToken);
        if (user is null)
        {
            return null;
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var calendar = await teamService.GetCalendarAsync(
            user.Id, user.Role, today.AddMonths(-2), today.AddMonths(10), cancellationToken);

        var sb = new StringBuilder();
        sb.AppendLine("BEGIN:VCALENDAR");
        sb.AppendLine("VERSION:2.0");
        sb.AppendLine("PRODID:-//LeaveManagement//TeamCalendar//EN");
        sb.AppendLine("X-WR-CALNAME:Team Leave Calendar");

        foreach (var holiday in calendar.Holidays)
        {
            sb.AppendLine("BEGIN:VEVENT");
            sb.AppendLine($"UID:holiday-{holiday.Id}@leavemanagement");
            sb.AppendLine($"DTSTART;VALUE=DATE:{holiday.Date:yyyyMMdd}");
            sb.AppendLine($"DTEND;VALUE=DATE:{holiday.Date.AddDays(1):yyyyMMdd}");
            sb.AppendLine($"SUMMARY:Public Holiday - {EscapeIcal(holiday.Name)}");
            sb.AppendLine("END:VEVENT");
        }

        foreach (var entry in calendar.Entries)
        {
            var half = entry.HalfDay == "Full" ? string.Empty : $" ({entry.HalfDay})";
            sb.AppendLine("BEGIN:VEVENT");
            sb.AppendLine($"UID:leave-{entry.Id}@leavemanagement");
            sb.AppendLine($"DTSTART;VALUE=DATE:{entry.StartDate:yyyyMMdd}");
            sb.AppendLine($"DTEND;VALUE=DATE:{entry.EndDate.AddDays(1):yyyyMMdd}");
            sb.AppendLine($"SUMMARY:{EscapeIcal(entry.EmployeeName)} - {entry.LeaveType}{half} [{entry.Status}]");
            sb.AppendLine("END:VEVENT");
        }

        sb.AppendLine("END:VCALENDAR");
        return sb.ToString();
    }

    public async Task<AnalyticsSummaryResponse> GetAnalyticsAsync(int year, CancellationToken cancellationToken)
    {
        var yearStart = new DateOnly(year, 1, 1);
        var yearEnd = new DateOnly(year, 12, 31);

        var rows = await (
            from r in dbContext.LeaveRequests.AsNoTracking()
            join p in dbContext.EmployeeProfiles.AsNoTracking() on r.EmployeeId equals p.UserId
            where r.StartDate >= yearStart && r.StartDate <= yearEnd
            select new
            {
                r.LeaveType,
                r.StartDate,
                r.Days,
                r.Status,
                r.CreatedAt,
                r.UpdatedAt,
                p.Department
            }).ToListAsync(cancellationToken);

        var decided = rows.Where(r => r.Status is LeaveRequestStatus.Approved or LeaveRequestStatus.Rejected).ToList();
        var avgHours = decided.Count == 0
            ? 0d
            : Math.Round(decided.Average(r => Math.Max(0, (r.UpdatedAt - r.CreatedAt).TotalHours)), 1);

        var byMonth = Enumerable.Range(1, 12)
            .Select(m =>
            {
                var items = rows.Where(r => r.StartDate.Month == m && r.Status is LeaveRequestStatus.Approved or LeaveRequestStatus.Pending).ToList();
                return new MonthlyLeaveStat(m, items.Count, items.Sum(i => i.Days));
            })
            .ToList();

        var byDept = rows
            .Where(r => r.Status is LeaveRequestStatus.Approved or LeaveRequestStatus.Pending)
            .GroupBy(r => string.IsNullOrWhiteSpace(r.Department) ? "Unassigned" : r.Department)
            .Select(g => new DepartmentLeaveStat(g.Key, g.Count(), g.Sum(x => x.Days)))
            .OrderByDescending(d => d.TotalDays)
            .ToList();

        var byType = rows
            .Where(r => r.Status is LeaveRequestStatus.Approved or LeaveRequestStatus.Pending)
            .GroupBy(r => r.LeaveType.ToString())
            .Select(g => new LeaveTypeStat(g.Key, g.Count(), g.Sum(x => x.Days)))
            .OrderByDescending(t => t.TotalDays)
            .ToList();

        return new AnalyticsSummaryResponse(
            year,
            rows.Count,
            rows.Count(r => r.Status == LeaveRequestStatus.Approved),
            rows.Count(r => r.Status == LeaveRequestStatus.Rejected),
            rows.Count(r => r.Status == LeaveRequestStatus.Pending),
            avgHours,
            byMonth,
            byDept,
            byType);
    }

    private Task<bool> CanAccessRequestAsync(
        Guid employeeId,
        Guid requesterId,
        UserRole role,
        CancellationToken cancellationToken)
    {
        return role switch
        {
            UserRole.HRAdmin => Task.FromResult(true),
            UserRole.Employee => Task.FromResult(employeeId == requesterId),
            UserRole.Manager => leaveRepo.IsManagerOfEmployeeAsync(requesterId, employeeId, cancellationToken),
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

    private static string EscapeIcal(string text) =>
        text.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace("\r\n", "\\n").Replace("\n", "\\n");

    private static LeaveAttachmentResponse ToResponse(LeaveAttachment a) =>
        new(a.Id, a.LeaveRequestId, a.FileName, a.ContentType, a.SizeBytes, a.CreatedAt);
}
