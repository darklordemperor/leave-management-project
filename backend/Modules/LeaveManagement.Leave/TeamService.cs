using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Data;

namespace LeaveManagement.Leave;

internal sealed class TeamService(ITeamRepository repository, ILeaveTypeRepository types, ITransactionRunner transactions)
{
    public async Task<TeamLeaveLimit?> GetLimitAsync(Guid managerId, CancellationToken cancellationToken)
    {
        return await repository.FindManagerProfileAsync(managerId, cancellationToken) is { } profile
            ? new TeamLeaveLimit(profile.MaxAwayPerDay)
            : null;
    }

    /// <summary>Only for new requests: who has a place keeps it, also when there are more than the new limit.</summary>
    public Task<bool> SetLimitAsync(Guid managerId, int? maxAwayPerDay, CancellationToken cancellationToken)
    {
        return transactions.RunAsync(async token =>
        {
            // Requests that are being checked against the old limit finish first
            if (await repository.LockManagerProfileAsync(managerId, token) is not { } profile)
            {
                return false;
            }

            profile.MaxAwayPerDay = maxAwayPerDay;
            await repository.SaveChangesAsync(token);
            return true;
        }, cancellationToken);
    }

    public async Task<LeaveAvailabilityResponse?> GetAvailabilityAsync(
        Guid employeeId,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken)
    {
        if (await repository.FindEmployeeProfileAsync(employeeId, cancellationToken) is not { } employee)
        {
            return null;
        }

        var holidays = await repository.ListHolidayDatesAsync(from, to, cancellationToken);
        int? limit = null;
        IReadOnlyList<DateOnly> fullDays = [];
        if (employee.ManagerId is { } managerId
            && (await repository.FindManagerProfileAsync(managerId, cancellationToken))?.MaxAwayPerDay is { } max)
        {
            limit = max;
            fullDays = TeamCalendar.FullDays(
                await repository.ListAwayAsync(managerId, from, to, employeeId, cancellationToken), from, to, max, holidays);
        }

        var others = (await types.ListAsync(cancellationToken))
            .Where(type => type is { IsBuiltIn: false, IsActive: true, DefaultDays: not null })
            .ToDictionary(
                type => type.Name,
                type => employee.OtherLeaveBalances.GetValueOrDefault(type.Name, type.DefaultDays!.Value));

        return new LeaveAvailabilityResponse(
            employee.AnnualLeaveBalance,
            employee.SickLeaveBalance,
            limit,
            fullDays,
            [.. holidays.Order()],
            others);
    }

    public async Task<TeamCalendarResponse> GetCalendarAsync(
        Guid requesterId,
        UserRole role,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken)
    {
        Guid? managerId = null;
        Guid? employeeOnlyId = null;
        if (role == UserRole.Manager)
        {
            managerId = requesterId;
        }
        else if (role == UserRole.Employee)
        {
            var employee = await repository.FindEmployeeProfileAsync(requesterId, cancellationToken);
            if (employee?.ManagerId is { } mId)
            {
                managerId = mId;
            }
            else
            {
                employeeOnlyId = requesterId;
            }
        }

        var entries = await repository.ListCalendarEntriesAsync(managerId, employeeOnlyId, from, to, cancellationToken);
        if (role == UserRole.Employee)
        {
            // That somebody is sick concerns only the manager and HR
            entries = [.. entries.Select(entry =>
                entry.EmployeeId == requesterId ? entry : entry with { LeaveType = TeamCalendarEntry.Away })];
        }

        var holidays = await ListHolidaysAsync(from, to, cancellationToken);
        return new TeamCalendarResponse(entries, holidays);
    }

    public async Task<IReadOnlyList<PublicHolidayResponse>> ListHolidaysAsync(
        DateOnly? from,
        DateOnly? to,
        CancellationToken cancellationToken)
    {
        var holidays = await repository.ListHolidaysAsync(from, to, cancellationToken);
        return [.. holidays.Select(h => new PublicHolidayResponse(h.Id, h.Date, h.Name, h.CreatedAt))];
    }

    public async Task<PublicHolidayResponse?> AddHolidayAsync(
        CreatePublicHolidayRequest request,
        CancellationToken cancellationToken)
    {
        var holiday = new PublicHoliday
        {
            Id = Guid.NewGuid(),
            Date = request.Date,
            Name = request.Name.Trim(),
            CreatedAt = DateTime.UtcNow
        };

        repository.AddHoliday(holiday);
        if (!await repository.TrySaveHolidayAsync(cancellationToken))
        {
            return null;
        }

        return new PublicHolidayResponse(holiday.Id, holiday.Date, holiday.Name, holiday.CreatedAt);
    }

    /// <summary>Adds all holidays of the file that are missing, or none when something is wrong with it.</summary>
    public async Task<(ImportPublicHolidaysResponse? Result, string? Error)> ImportHolidaysAsync(
        IFormFile file,
        CancellationToken cancellationToken)
    {
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (extension is not (".csv" or ".ics") || file.Length > HolidayFile.MaxBytes)
        {
            return (null, "Choose a .csv or .ics file of at most 1 MB.");
        }

        using var content = new MemoryStream();
        await file.CopyToAsync(content, cancellationToken);
        var (holidays, error) = HolidayFile.Read(content.ToArray(), isCalendar: extension == ".ics");
        if (error is not null)
        {
            return (null, error);
        }

        var added = await repository.AddMissingHolidaysAsync(holidays, DateTime.UtcNow, cancellationToken);
        return (new ImportPublicHolidaysResponse(added, holidays.Count - added), null);
    }

    public Task<bool> DeleteHolidayAsync(Guid id, CancellationToken cancellationToken)
    {
        return repository.DeleteHolidayAsync(id, cancellationToken);
    }
}
