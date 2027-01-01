using LeaveManagement.Identity.Contracts;
using LeaveManagement.Shared.Api;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Identity;

/// <summary>Reads only the columns that others may see, so no password hash leaves the database.</summary>
internal sealed class UserDirectory(AppDbContext dbContext) : IUserDirectory
{
    public async Task<IReadOnlyList<UserSummary>> ListUsersAsync(CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        return await dbContext.Users
            .AsNoTracking()
            .OrderByDescending(user => user.CreatedAt)
            .ThenByDescending(user => user.Id)
            .Select(user => new UserSummary(
                user.Id, user.Username, user.Role, user.CreatedAt,
                user.IsActive, user.LockoutEndUtc != null && user.LockoutEndUtc > now, user.TwoFactorEnabledAt != null))
            .ToListAsync(cancellationToken);
    }

    public async Task<Page<UserSummary>> ListUsersPageAsync(
        PageRequest page,
        string? search = null,
        UserRole? role = null,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var query = dbContext.Users.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";
            query = query.Where(user => EF.Functions.ILike(user.Username, pattern));
        }

        if (role is { } roleFilter)
        {
            query = query.Where(user => user.Role == roleFilter);
        }

        if (page.After is { } after)
        {
            query = query.Where(user => EF.Functions.LessThan(
                ValueTuple.Create(user.CreatedAt, user.Id),
                ValueTuple.Create(after.CreatedAt, after.Id)));
        }

        var rows = await query
            .OrderByDescending(user => user.CreatedAt)
            .ThenByDescending(user => user.Id)
            .Take(page.Limit + 1)
            .Select(user => new UserSummary(
                user.Id, user.Username, user.Role, user.CreatedAt,
                user.IsActive, user.LockoutEndUtc != null && user.LockoutEndUtc > now, user.TwoFactorEnabledAt != null))
            .ToListAsync(cancellationToken);

        return Page<UserSummary>.From(rows, page.Limit, user => new PageCursor(user.CreatedAt, user.Id));
    }

    public Task<UserSummary?> FindUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        return dbContext.Users
            .AsNoTracking()
            .Where(user => user.Id == userId)
            .Select(user => new UserSummary(
                user.Id, user.Username, user.Role, user.CreatedAt,
                user.IsActive, user.LockoutEndUtc != null && user.LockoutEndUtc > now, user.TwoFactorEnabledAt != null))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public Task<UserSummary?> FindManagerByUsernameAsync(string username, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        return dbContext.Users
            .AsNoTracking()
            .Where(user => user.Username == username && user.Role == UserRole.Manager && user.IsActive)
            .Select(user => new UserSummary(
                user.Id, user.Username, user.Role, user.CreatedAt,
                user.IsActive, user.LockoutEndUtc != null && user.LockoutEndUtc > now, user.TwoFactorEnabledAt != null))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> ListActiveUserIdsAsync(UserRole role, CancellationToken cancellationToken)
    {
        return await dbContext.Users
            .AsNoTracking()
            .Where(user => user.Role == role && user.IsActive)
            .OrderBy(user => user.Id)
            .Select(user => user.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, string>> GetUsernamesAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken)
    {
        if (userIds.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        return await dbContext.Users
            .AsNoTracking()
            .Where(user => userIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.Username, cancellationToken);
    }
}
