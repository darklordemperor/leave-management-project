using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Data;

namespace LeaveManagement.Leave;

internal sealed class TeamService(ITeamRepository repository, ITransactionRunner transactions)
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

        int? limit = null;
        IReadOnlyList<DateOnly> fullDays = [];
        if (employee.ManagerId is { } managerId
            && (await repository.FindManagerProfileAsync(managerId, cancellationToken))?.MaxAwayPerDay is { } max)
        {
            limit = max;
            fullDays = TeamCalendar.FullDays(
                await repository.ListAwayAsync(managerId, from, to, employeeId, cancellationToken), from, to, max);
        }

        return new LeaveAvailabilityResponse(employee.AnnualLeaveBalance, employee.SickLeaveBalance, limit, fullDays);
    }
}
