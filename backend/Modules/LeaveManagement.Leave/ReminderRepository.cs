using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Leave;

internal sealed class ReminderRepository(AppDbContext dbContext) : IReminderRepository
{
    public async Task<IReadOnlyList<DueReminder>> ListDueAsync(
        DateTime now,
        DateTime createdBefore,
        DateTime expiresBefore,
        int limit,
        CancellationToken cancellationToken)
    {
        var reminders = dbContext.LeaveReminders;
        var due =
            from request in dbContext.LeaveRequests
            join profile in dbContext.EmployeeProfiles on request.EmployeeId equals profile.UserId
            where request.Status == LeaveRequestStatus.Pending
                  && request.ExpiresAt > now
                  && (request.CreatedAt <= createdBefore || request.ExpiresAt <= expiresBefore)
            select new
            {
                request.Id,
                request.CreatedAt,
                // HR has to answer when the manager has
                ManagerId = request.ManagerApprovedAt == null ? profile.ManagerId : null,
                Type = request.ExpiresAt <= expiresBefore ? LeaveReminder.ExpiringSoon : LeaveReminder.Pending48Hours
            };

        // Without the filter on what was sent, old requests that are still pending would fill every batch
        return await due
            .Where(item => !reminders.Any(sent =>
                sent.LeaveRequestId == item.Id && sent.ReminderType == item.Type))
            .OrderBy(item => item.CreatedAt)
            .ThenBy(item => item.Id)
            .Take(limit)
            .Select(item => new DueReminder(item.Id, item.ManagerId, item.Type))
            .ToListAsync(cancellationToken);
    }

    public Task<bool> ExistsAsync(Guid leaveRequestId, string reminderType, CancellationToken cancellationToken)
    {
        return dbContext.LeaveReminders.AnyAsync(
            sent => sent.LeaveRequestId == leaveRequestId && sent.ReminderType == reminderType, cancellationToken);
    }

    public void Add(LeaveReminder reminder)
    {
        dbContext.LeaveReminders.Add(reminder);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        return dbContext.SaveChangesAsync(cancellationToken);
    }
}
