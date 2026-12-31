using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;

namespace LeaveManagement.Leave;

internal sealed class AnalyticsService(IAnalyticsRepository repository)
{
    /// <summary>Everybody for HR admins. A manager only sees the own team, like in the calendar.</summary>
    public async Task<AnalyticsSummaryResponse> GetSummaryAsync(
        int year,
        Guid requesterId,
        UserRole role,
        CancellationToken cancellationToken)
    {
        var rows = await repository.ListByStartYearAsync(
            year, role == UserRole.HRAdmin ? null : requesterId, cancellationToken);

        var decided = rows.Where(r => r.Status is LeaveRequestStatus.Approved or LeaveRequestStatus.Rejected).ToList();
        var avgHours = decided.Count == 0
            ? 0d
            : Math.Round(decided.Average(r => Math.Max(0, (r.UpdatedAt - r.CreatedAt).TotalHours)), 1);

        var byMonth = Enumerable.Range(1, 12)
            .Select(m =>
            {
                var items = rows.Where(r => r.StartDate.Month == m && r.Status is LeaveRequestStatus.Approved or LeaveRequestStatus.Pending).ToList();
                return new MonthlyLeaveStat(m, items.Count, items.Sum(i => i.Days));
            })
            .ToList();

        var byDept = rows
            .Where(r => r.Status is LeaveRequestStatus.Approved or LeaveRequestStatus.Pending)
            .GroupBy(r => string.IsNullOrWhiteSpace(r.Department) ? "Unassigned" : r.Department)
            .Select(g => new DepartmentLeaveStat(g.Key, g.Count(), g.Sum(x => x.Days)))
            .OrderByDescending(d => d.TotalDays)
            .ToList();

        var byType = rows
            .Where(r => r.Status is LeaveRequestStatus.Approved or LeaveRequestStatus.Pending)
            .GroupBy(r => r.LeaveType.ToString())
            .Select(g => new LeaveTypeStat(g.Key, g.Count(), g.Sum(x => x.Days)))
            .OrderByDescending(t => t.TotalDays)
            .ToList();

        return new AnalyticsSummaryResponse(
            year,
            rows.Count,
            rows.Count(r => r.Status == LeaveRequestStatus.Approved),
            rows.Count(r => r.Status == LeaveRequestStatus.Rejected),
            rows.Count(r => r.Status == LeaveRequestStatus.Pending),
            avgHours,
            byMonth,
            byDept,
            byType);
    }
}
