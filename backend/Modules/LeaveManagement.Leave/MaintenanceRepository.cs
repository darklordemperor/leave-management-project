using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Leave;

internal sealed class MaintenanceRepository(AppDbContext dbContext) : IMaintenanceRepository
{
    public async Task<IReadOnlyList<DueDeparture>> ListDeparturesAsync(DateOnly today, CancellationToken cancellationToken)
    {
        // The same condition as the filter of the index
        return await dbContext.EmployeeProfiles
            .Where(profile => profile.LastWorkingDay != null && !profile.IsAccountClosed && profile.LastWorkingDay < today)
            .OrderBy(profile => profile.LastWorkingDay)
            .Select(profile => new DueDeparture(
                profile.UserId, profile.LastDaySetByUserId ?? profile.UserId, profile.ReplacementManagerId))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> ListToRemindAsync(int balanceYear, int limit, CancellationToken cancellationToken)
    {
        return await dbContext.EmployeeProfiles
            .Where(profile => profile.CarriedOverDaysLeft > 0
                              && profile.BalanceYear == balanceYear
                              && (profile.CarryOverReminderYear == null || profile.CarryOverReminderYear < balanceYear))
            .OrderBy(profile => profile.UserId)
            .Select(profile => profile.UserId)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> ListWithCarriedOverDaysAsync(
        int fromYear,
        int toYear,
        int limit,
        CancellationToken cancellationToken)
    {
        return await dbContext.EmployeeProfiles
            .Where(profile => profile.CarriedOverDaysLeft > 0
                              && profile.BalanceYear >= fromYear
                              && profile.BalanceYear <= toYear)
            .OrderBy(profile => profile.UserId)
            .Select(profile => profile.UserId)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> ListWithExpiredOvertimeAsync(
        DateOnly today,
        int limit,
        CancellationToken cancellationToken)
    {
        return await dbContext.EmployeeProfiles
            .Where(profile => profile.CompensatoryExpiresOn != null && profile.CompensatoryExpiresOn < today)
            .OrderBy(profile => profile.UserId)
            .Select(profile => profile.UserId)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<LeaveAttachment>> ListAttachmentsBeforeAsync(
        DateOnly day,
        int limit,
        CancellationToken cancellationToken)
    {
        var requests = dbContext.LeaveRequests.Where(
            request => request.EndDate < day && request.Status != LeaveRequestStatus.Pending);
        return await dbContext.LeaveAttachments.AsNoTracking()
            .Where(attachment => requests.Any(request => request.Id == attachment.LeaveRequestId))
            .OrderBy(attachment => attachment.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    public Task DeleteAttachmentAsync(Guid id, CancellationToken cancellationToken)
    {
        return dbContext.LeaveAttachments.Where(attachment => attachment.Id == id).ExecuteDeleteAsync(cancellationToken);
    }
}
