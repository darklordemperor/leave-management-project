using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Api;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Leave;

internal sealed class IntegrationRepository(AppDbContext dbContext) : IIntegrationRepository
{
    public async Task<IReadOnlyList<LeaveRequest>> ListAsync(
        DateOnly? from,
        DateOnly? to,
        DateTime? changedSince,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var query = dbContext.LeaveRequests.AsNoTracking()
            .Where(request => request.Status == LeaveRequestStatus.Approved || request.Status == LeaveRequestStatus.Cancelled);
        if (from is not null)
        {
            query = query.Where(request => request.EndDate >= from);
        }

        if (to is not null)
        {
            query = query.Where(request => request.StartDate <= to);
        }

        if (changedSince is not null)
        {
            query = query.Where(request => request.UpdatedAt >= changedSince);
        }

        if (page.After is { } after)
        {
            query = query.Where(request => EF.Functions.GreaterThan(
                ValueTuple.Create(request.UpdatedAt, request.Id), ValueTuple.Create(after.CreatedAt, after.Id)));
        }

        return await query
            .OrderBy(request => request.UpdatedAt)
            .ThenBy(request => request.Id)
            .Take(page.Limit + 1)
            .ToListAsync(cancellationToken);
    }
}
