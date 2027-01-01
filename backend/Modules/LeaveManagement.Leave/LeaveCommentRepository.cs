using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Api;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Leave;

internal interface ILeaveCommentRepository
{
    /// <summary>One entry more than the limit when there is a next page, newest first.</summary>
    Task<IReadOnlyList<LeaveComment>> ListAsync(Guid leaveRequestId, PageRequest page, CancellationToken cancellationToken);

    /// <summary>How many comments each request has. Requests without one are missing.</summary>
    Task<IReadOnlyDictionary<Guid, int>> CountAsync(
        IReadOnlyCollection<Guid> leaveRequestIds,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> ListAuthorsAsync(Guid leaveRequestId, CancellationToken cancellationToken);

    /// <summary>The manager of an employee, or null.</summary>
    Task<Guid?> FindManagerAsync(Guid employeeId, CancellationToken cancellationToken);

    void Add(LeaveComment comment);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

internal sealed class LeaveCommentRepository(AppDbContext dbContext) : ILeaveCommentRepository
{
    public async Task<IReadOnlyList<LeaveComment>> ListAsync(
        Guid leaveRequestId,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var comments = dbContext.LeaveComments.AsNoTracking().Where(comment => comment.LeaveRequestId == leaveRequestId);
        if (page.After is { } after)
        {
            comments = comments.Where(comment => EF.Functions.LessThan(
                ValueTuple.Create(comment.CreatedAt, comment.Id),
                ValueTuple.Create(after.CreatedAt, after.Id)));
        }

        return await comments
            .OrderByDescending(comment => comment.CreatedAt)
            .ThenByDescending(comment => comment.Id)
            .Take(page.Limit + 1)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, int>> CountAsync(
        IReadOnlyCollection<Guid> leaveRequestIds,
        CancellationToken cancellationToken)
    {
        return await dbContext.LeaveComments
            .Where(comment => leaveRequestIds.Contains(comment.LeaveRequestId))
            .GroupBy(comment => comment.LeaveRequestId)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Key, group => group.Count, cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> ListAuthorsAsync(Guid leaveRequestId, CancellationToken cancellationToken)
    {
        return await dbContext.LeaveComments
            .Where(comment => comment.LeaveRequestId == leaveRequestId)
            .Select(comment => comment.AuthorUserId)
            .Distinct()
            .ToListAsync(cancellationToken);
    }

    public Task<Guid?> FindManagerAsync(Guid employeeId, CancellationToken cancellationToken)
    {
        return dbContext.EmployeeProfiles
            .Where(profile => profile.UserId == employeeId)
            .Select(profile => profile.ManagerId)
            .SingleOrDefaultAsync(cancellationToken);
    }

    public void Add(LeaveComment comment) => dbContext.LeaveComments.Add(comment);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => dbContext.SaveChangesAsync(cancellationToken);
}
