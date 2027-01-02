using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Leave;

internal sealed class TeamSummaryRepository(AppDbContext dbContext) : ITeamSummary
{
    public async Task<TeamSummary> GetAsync(
        Guid userId,
        UserRole role,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken)
    {
        var isHr = role == UserRole.HRAdmin;
        // "from" is a keyword in the queries below
        var firstDay = from;
        var delegations = dbContext.ManagerDelegations;
        var profiles = dbContext.EmployeeProfiles.AsNoTracking();
        // Whom they decide about today
        var team = isHr
            ? profiles.Where(profile => profile.ManagerId == null)
            : profiles.Where(profile => profile.ManagerId != null
                && (profile.ManagerId == userId
                    || delegations.Any(delegation => delegation.ManagerId == profile.ManagerId
                                                     && delegation.DelegateManagerId == userId
                                                     && delegation.StartDate <= from
                                                     && delegation.EndDate >= from)));
        var requests = dbContext.LeaveRequests.AsNoTracking();
        var toDecide =
            from request in requests
            join profile in profiles on request.EmployeeId equals profile.UserId
            where request.Status == LeaveRequestStatus.Pending
                  && (isHr
                      ? profile.ManagerId == null || request.ManagerApprovedAt != null
                      : request.ManagerApprovedAt == null && team.Any(member => member.UserId == profile.UserId))
            orderby request.CreatedAt, request.Id
            select new { profile.FirstName, profile.LastName, request.StartDate, request.EndDate };
        var away =
            from request in requests
            join profile in isHr ? profiles : team on request.EmployeeId equals profile.UserId
            where request.Status == LeaveRequestStatus.Approved && request.StartDate <= to && request.EndDate >= firstDay
            orderby request.StartDate, profile.FirstName, profile.LastName
            select new { profile.FirstName, profile.LastName, request.StartDate, request.EndDate };

        var waiting = await toDecide.Take(TeamSummary.MaxNames).ToListAsync(cancellationToken);
        var absent = await away.Take(TeamSummary.MaxNames).ToListAsync(cancellationToken);
        return new TeamSummary(
            [.. waiting.Select(leave => ToLeave(leave.FirstName, leave.LastName, leave.StartDate, leave.EndDate))],
            await toDecide.CountAsync(cancellationToken),
            await requests.CountAsync(
                request => request.Status == LeaveRequestStatus.Approved
                           && request.CancellationRequestedAt != null
                           && team.Any(member => member.UserId == request.EmployeeId),
                cancellationToken),
            await dbContext.OvertimeRequests.CountAsync(
                request => request.Status == OvertimeStatus.Pending
                           && team.Any(member => member.UserId == request.EmployeeId),
                cancellationToken),
            [.. absent.Select(leave => ToLeave(leave.FirstName, leave.LastName, leave.StartDate, leave.EndDate))],
            await away.CountAsync(cancellationToken));
    }

    private static SummaryLeave ToLeave(string firstName, string lastName, DateOnly start, DateOnly end)
    {
        return new SummaryLeave($"{firstName} {lastName}".Trim(), start, end);
    }
}
