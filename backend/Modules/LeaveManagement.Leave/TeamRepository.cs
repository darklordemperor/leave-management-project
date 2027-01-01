using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LeaveManagement.Leave;

internal sealed class TeamRepository(AppDbContext dbContext) : ITeamRepository
{
    public Task<EmployeeProfile?> FindEmployeeProfileAsync(Guid userId, CancellationToken cancellationToken)
    {
        return dbContext.EmployeeProfiles.AsNoTracking()
            .SingleOrDefaultAsync(profile => profile.UserId == userId, cancellationToken);
    }

    public Task<ManagerProfile?> FindManagerProfileAsync(Guid userId, CancellationToken cancellationToken)
    {
        return dbContext.ManagerProfiles.AsNoTracking()
            .SingleOrDefaultAsync(profile => profile.UserId == userId, cancellationToken);
    }

    public async Task<ManagerProfile?> LockManagerProfileAsync(Guid userId, CancellationToken cancellationToken)
    {
        var profiles = await dbContext.ManagerProfiles
            .FromSql($"""SELECT * FROM leave."ManagerProfiles" WHERE "UserId" = {userId} FOR UPDATE""")
            .ToListAsync(cancellationToken);
        return profiles.SingleOrDefault();
    }

    public void AddManagerProfile(ManagerProfile profile)
    {
        dbContext.ManagerProfiles.Add(profile);
    }

    public void RemoveManagerProfile(ManagerProfile profile)
    {
        dbContext.ManagerProfiles.Remove(profile);
    }

    public async Task<IReadOnlyList<AwayPeriod>> ListAwayAsync(
        Guid managerId,
        DateOnly from,
        DateOnly to,
        Guid employeeId,
        CancellationToken cancellationToken)
    {
        var team = dbContext.EmployeeProfiles.Where(profile => profile.ManagerId == managerId);
        var withoutLimit = dbContext.LeaveTypes.Where(type => !type.CountsForTeamLimit);
        return await dbContext.LeaveRequests
            .Where(request =>
                (request.Status == LeaveRequestStatus.Pending || request.Status == LeaveRequestStatus.Approved)
                && request.LeaveType != LeaveType.Sick
                && !withoutLimit.Any(type => type.Name == request.LeaveType)
                && request.EmployeeId != employeeId
                && request.StartDate <= to
                && request.EndDate >= from
                && team.Any(profile => profile.UserId == request.EmployeeId))
            .Select(request => new AwayPeriod(request.StartDate, request.EndDate))
            .ToListAsync(cancellationToken);
    }

    public async Task<HashSet<DateOnly>> ListHolidayDatesAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var dates = await dbContext.PublicHolidays
            .AsNoTracking()
            .Where(h => h.Date >= from && h.Date <= to)
            .Select(h => h.Date)
            .ToListAsync(cancellationToken);
        return [.. dates];
    }

    public async Task<IReadOnlyList<PublicHoliday>> ListHolidaysAsync(DateOnly? from, DateOnly? to, CancellationToken cancellationToken)
    {
        var query = dbContext.PublicHolidays.AsNoTracking();
        if (from is { } start)
        {
            query = query.Where(h => h.Date >= start);
        }

        if (to is { } end)
        {
            query = query.Where(h => h.Date <= end);
        }

        return await query.OrderBy(h => h.Date).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<TeamCalendarEntry>> ListCalendarEntriesAsync(
        Guid? managerId,
        Guid? requesterId,
        DateOnly startDate,
        DateOnly endDate,
        CancellationToken cancellationToken)
    {
        var profiles = dbContext.EmployeeProfiles.AsNoTracking();
        if (managerId is { } mId)
        {
            profiles = profiles.Where(p => p.ManagerId == mId || p.UserId == mId);
        }
        else if (requesterId is { } id)
        {
            profiles = profiles.Where(p => p.UserId == id);
        }

        var rows = await (
            from request in dbContext.LeaveRequests.AsNoTracking()
            join profile in profiles on request.EmployeeId equals profile.UserId
            where (request.Status == LeaveRequestStatus.Pending || request.Status == LeaveRequestStatus.Approved)
                  && request.StartDate <= endDate
                  && request.EndDate >= startDate
            orderby request.StartDate, profile.FirstName, profile.LastName
            select new
            {
                request.Id,
                request.EmployeeId,
                profile.FirstName,
                profile.LastName,
                request.LeaveType,
                request.StartDate,
                request.EndDate,
                request.Days,
                request.HalfDay,
                request.Status
            }).ToListAsync(cancellationToken);

        return
        [
            .. rows.Select(r => new TeamCalendarEntry(
                r.Id,
                r.EmployeeId,
                $"{r.FirstName} {r.LastName}".Trim(),
                r.LeaveType,
                r.StartDate,
                r.EndDate,
                r.Days,
                r.HalfDay.ToString(),
                r.Status.ToString()))
        ];
    }

    public void AddHoliday(PublicHoliday holiday)
    {
        dbContext.PublicHolidays.Add(holiday);
    }

    public async Task<bool> TrySaveHolidayAsync(CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "IX_PublicHolidays_Date"
        })
        {
            return false;
        }
    }

    public async Task<IReadOnlyList<DateOnly>> AddMissingHolidaysAsync(
        IReadOnlyCollection<(DateOnly Date, string Name)> holidays,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var dates = holidays.Select(holiday => holiday.Date).ToArray();
        var names = holidays.Select(holiday => holiday.Name).ToArray();
        return await dbContext.Database.SqlQuery<DateOnly>($"""
            INSERT INTO leave."PublicHolidays" ("Id", "Date", "Name", "CreatedAt")
            SELECT gen_random_uuid(), holiday.date, holiday.name, {now}
            FROM unnest({dates}, {names}) AS holiday (date, name)
            ON CONFLICT ("Date") DO NOTHING
            RETURNING "Date" AS "Value"
            """).ToListAsync(cancellationToken);
    }

    public async Task<PublicHoliday?> DeleteHolidayAsync(Guid id, CancellationToken cancellationToken)
    {
        var holiday = await dbContext.PublicHolidays.AsNoTracking()
            .SingleOrDefaultAsync(h => h.Id == id, cancellationToken);
        return holiday is not null
               && await dbContext.PublicHolidays.Where(h => h.Id == id).ExecuteDeleteAsync(cancellationToken) == 1
            ? holiday
            : null;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        return dbContext.SaveChangesAsync(cancellationToken);
    }
}
