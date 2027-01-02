using LeaveManagement.Identity.Domain;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Identity;

internal sealed class ApiKeyRepository(AppDbContext dbContext) : IApiKeyRepository
{
    public async Task<IReadOnlyList<ApiKey>> ListAsync(CancellationToken cancellationToken)
    {
        return await dbContext.ApiKeys.AsNoTracking().OrderBy(key => key.CreatedAt).ToListAsync(cancellationToken);
    }

    public async Task<int> LockAndCountAsync(CancellationToken cancellationToken)
    {
        await dbContext.Database.ExecuteSqlRawAsync(
            """LOCK TABLE identity."ApiKeys" IN SHARE ROW EXCLUSIVE MODE""", cancellationToken);
        return await dbContext.ApiKeys.CountAsync(cancellationToken);
    }

    public Task AddAsync(ApiKey key, CancellationToken cancellationToken)
    {
        dbContext.ApiKeys.Add(key);
        return dbContext.SaveChangesAsync(cancellationToken);
    }

    public Task<ApiKey?> FindValidAsync(string keyHash, DateTime now, CancellationToken cancellationToken)
    {
        return dbContext.ApiKeys.AsNoTracking()
            .SingleOrDefaultAsync(
                key => key.KeyHash == keyHash && (key.ExpiresAt == null || key.ExpiresAt > now), cancellationToken);
    }

    public Task MarkUsedAsync(Guid id, DateTime now, DateTime notAfter, CancellationToken cancellationToken)
    {
        return dbContext.ApiKeys
            .Where(key => key.Id == id && (key.LastUsedAt == null || key.LastUsedAt <= notAfter))
            .ExecuteUpdateAsync(set => set.SetProperty(key => key.LastUsedAt, now), cancellationToken);
    }

    public async Task<string?> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var name = await dbContext.ApiKeys.Where(key => key.Id == id)
            .Select(key => key.Name)
            .SingleOrDefaultAsync(cancellationToken);
        return name is not null
               && await dbContext.ApiKeys.Where(key => key.Id == id).ExecuteDeleteAsync(cancellationToken) == 1
            ? name
            : null;
    }
}
