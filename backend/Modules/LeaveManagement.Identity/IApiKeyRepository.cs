using LeaveManagement.Identity.Domain;

namespace LeaveManagement.Identity;

internal interface IApiKeyRepository
{
    Task<IReadOnlyList<ApiKey>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Until the end of the transaction nobody else can add one.</summary>
    Task<int> LockAndCountAsync(CancellationToken cancellationToken);

    Task AddAsync(ApiKey key, CancellationToken cancellationToken);

    Task<ApiKey?> FindValidAsync(string keyHash, DateTime now, CancellationToken cancellationToken);

    /// <summary>Does nothing when it was used after <paramref name="notAfter"/>.</summary>
    Task MarkUsedAsync(Guid id, DateTime now, DateTime notAfter, CancellationToken cancellationToken);

    Task<string?> DeleteAsync(Guid id, CancellationToken cancellationToken);
}
