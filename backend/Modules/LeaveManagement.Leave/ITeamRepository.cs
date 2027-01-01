using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;

namespace LeaveManagement.Leave;

/// <summary>A team is everybody with the same manager.</summary>
internal interface ITeamRepository
{
    Task<EmployeeProfile?> FindEmployeeProfileAsync(Guid userId, CancellationToken cancellationToken);

    Task<ManagerProfile?> FindManagerProfileAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Stands for a lock on the places of the team: who has it can count them and take one. Employee profiles have to be
    /// locked before, and leave requests after it.
    /// </summary>
    Task<ManagerProfile?> LockManagerProfileAsync(Guid userId, CancellationToken cancellationToken);

    void AddManagerProfile(ManagerProfile profile);

    void RemoveManagerProfile(ManagerProfile profile);

    /// <summary>
    /// Pending and approved leave of the others in the team that shares a day with the period, without sick leave. The own
    /// leave of an employee does not take a place away from them.
    /// </summary>
    Task<IReadOnlyList<AwayPeriod>> ListAwayAsync(
        Guid managerId,
        DateOnly from,
        DateOnly to,
        Guid employeeId,
        CancellationToken cancellationToken);

    Task<HashSet<DateOnly>> ListHolidayDatesAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);

    Task<IReadOnlyList<PublicHoliday>> ListHolidaysAsync(DateOnly? from, DateOnly? to, CancellationToken cancellationToken);

    /// <summary>The manager, the team, and the requester, or everybody for HR.</summary>
    Task<IReadOnlyList<TeamCalendarEntry>> ListCalendarEntriesAsync(
        Guid? managerId,
        Guid? requesterId,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken);

    void AddHoliday(PublicHoliday holiday);

    Task<bool> TrySaveHolidayAsync(CancellationToken cancellationToken);

    /// <summary>Returns the dates that are new. A date that is a holiday already stays as it is.</summary>
    Task<IReadOnlyList<DateOnly>> AddMissingHolidaysAsync(
        IReadOnlyCollection<(DateOnly Date, string Name)> holidays, DateTime now, CancellationToken cancellationToken);

    /// <summary>Returns the deleted holiday, or null.</summary>
    Task<PublicHoliday?> DeleteHolidayAsync(Guid id, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
