using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Leave;

internal sealed class CalendarFeedRepository(AppDbContext dbContext) : ICalendarFeedRepository
{
    public Task<CalendarFeedToken?> FindByUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        return dbContext.CalendarFeedTokens.SingleOrDefaultAsync(t => t.UserId == userId, cancellationToken);
    }

    public Task<CalendarFeedToken?> FindByTokenAsync(string token, CancellationToken cancellationToken)
    {
        return dbContext.CalendarFeedTokens.AsNoTracking()
            .SingleOrDefaultAsync(t => t.Token == token, cancellationToken);
    }

    public void Add(CalendarFeedToken feedToken)
    {
        dbContext.CalendarFeedTokens.Add(feedToken);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        return dbContext.SaveChangesAsync(cancellationToken);
    }
}
