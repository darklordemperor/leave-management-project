using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Data;

namespace LeaveManagement.Leave;

internal sealed class TeamService(
    ITeamRepository repository,
    ILeaveTypeRepository types,
    ILeavePolicyRepository policies,
    ITransactionRunner transactions)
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
                await repository.ListAwayAsync(managerId, from, to, employeeId, cancellationToken),
                from,
                to,
                max,
                holidays,
                employee.WorkingDays);
        }

        var withBalance = (await types.ListAsync(cancellationToken))
            .Where(type => type is { IsActive: true, DefaultDays: not null })
            .ToList();
        var years = Enumerable.Range(from.Year, to.Year - from.Year + 1)
            .Where(year => year > employee.BalanceYear)
            .Prepend(employee.BalanceYear)
            .Select(year => new LeaveYearBalance(
                year,
                employee.DaysLeftIn(year, withBalance.Single(type => type.Name == LeaveType.Annual)),
                employee.DaysLeftIn(year, withBalance.Single(type => type.Name == LeaveType.Sick)),
                withBalance.Where(type => !type.IsBuiltIn)
                    .ToDictionary(type => type.Name, type => employee.DaysLeftIn(year, type))))
            .ToList();

        return new LeaveAvailabilityResponse(
            employee.AnnualLeaveBalance,
            employee.SickLeaveBalance,
            limit,
            fullDays,
            [.. holidays.Order()],
            years[0].OtherDaysLeft,
            years[0].Year,
            years[1..],
            WorkWeek.ToNames(employee.WorkingDays),
            employee.CarriedOverDaysLeft,
            (await policies.GetAsync(cancellationToken)).CarryOverExpiresOn(employee.BalanceYear),
            employee.LastWorkingDay);
    }

    public async Task<TeamCalendarResponse> GetCalendarAsync(
        Guid requesterId,
        UserRole role,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken)
    {
        var managerId = role switch
        {
            UserRole.Manager => requesterId,
            UserRole.Employee => (await repository.FindEmployeeProfileAsync(requesterId, cancellationToken))?.ManagerId,
            _ => null
        };
        var entries = await repository.ListCalendarEntriesAsync(
            managerId, role == UserRole.HRAdmin ? null : requesterId, from, to, cancellationToken);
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
}
