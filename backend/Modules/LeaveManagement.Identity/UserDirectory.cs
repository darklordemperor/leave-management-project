using LeaveManagement.Identity.Contracts;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Identity;

/// <summary>Reads only the columns that others may see, so no password hash leaves the database.</summary>
internal sealed class UserDirectory(AppDbContext dbContext) : IUserDirectory
{
    public async Task<IReadOnlyList<UserSummary>> ListUsersAsync(CancellationToken cancellationToken)
    {
        return await dbContext.Users
            .OrderByDescending(user => user.CreatedAt)
            .Select(user => new UserSummary(user.Id, user.Username, user.Role, user.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, string>> GetUsernamesAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken)
    {
        return await dbContext.Users
            .Where(user => userIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.Username, cancellationToken);
    }
}
