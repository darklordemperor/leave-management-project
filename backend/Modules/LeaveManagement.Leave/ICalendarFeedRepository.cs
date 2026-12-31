using LeaveManagement.Leave.Domain;

namespace LeaveManagement.Leave;

internal interface ICalendarFeedRepository
{
    Task<CalendarFeedToken?> FindByUserAsync(Guid userId, CancellationToken cancellationToken);

    Task<CalendarFeedToken?> FindByTokenAsync(string token, CancellationToken cancellationToken);

    void Add(CalendarFeedToken feedToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
