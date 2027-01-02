using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Leave;

/// <summary>Everything that the module knows about one person.</summary>
internal sealed record PersonalData(
    EmployeeProfile? Profile,
    IReadOnlyList<LeaveRequest> LeaveRequests,
    IReadOnlyList<LeaveBalanceChange> BalanceChanges,
    IReadOnlyList<OvertimeRequest> Overtime,
    IReadOnlyList<LeaveComment> Comments,
    IReadOnlyList<LeaveAttachment> Attachments,
    IReadOnlyList<LeaveDraft> Drafts);

internal interface IPersonalDataRepository
{
    Task<PersonalData> ReadAsync(Guid userId, CancellationToken cancellationToken);
}

internal sealed class PersonalDataRepository(AppDbContext dbContext) : IPersonalDataRepository
{
    public async Task<PersonalData> ReadAsync(Guid userId, CancellationToken cancellationToken)
    {
        var requests = dbContext.LeaveRequests.AsNoTracking().Where(request => request.EmployeeId == userId);
        var profile = await dbContext.EmployeeProfiles.AsNoTracking()
            .SingleOrDefaultAsync(profile => profile.UserId == userId, cancellationToken);
        var profileId = profile?.Id ?? Guid.Empty;
        return new PersonalData(
            profile,
            await requests.OrderBy(request => request.CreatedAt).ToListAsync(cancellationToken),
            await dbContext.LeaveBalanceChanges.AsNoTracking()
                .Where(change => change.EmployeeProfileId == profileId)
                .OrderBy(change => change.CreatedAt)
                .ThenBy(change => change.Id)
                .ToListAsync(cancellationToken),
            await dbContext.OvertimeRequests.AsNoTracking()
                .Where(request => request.EmployeeId == userId)
                .OrderBy(request => request.CreatedAt)
                .ToListAsync(cancellationToken),
            // What others wrote about the own leave, and what the person wrote about the leave of others
            await dbContext.LeaveComments.AsNoTracking()
                .Where(comment => comment.AuthorUserId == userId
                                  || requests.Any(request => request.Id == comment.LeaveRequestId))
                .OrderBy(comment => comment.CreatedAt)
                .ToListAsync(cancellationToken),
            await dbContext.LeaveAttachments.AsNoTracking()
                .Where(attachment => requests.Any(request => request.Id == attachment.LeaveRequestId))
                .OrderBy(attachment => attachment.CreatedAt)
                .ToListAsync(cancellationToken),
            await dbContext.LeaveDrafts.AsNoTracking()
                .Where(draft => draft.EmployeeId == userId)
                .OrderBy(draft => draft.UpdatedAt)
                .ToListAsync(cancellationToken));
    }
}
