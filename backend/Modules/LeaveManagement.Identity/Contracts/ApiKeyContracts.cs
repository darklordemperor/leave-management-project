namespace LeaveManagement.Identity.Contracts;

/// <summary>How other systems sign in. Only endpoints that ask for this policy take a key.</summary>
public static class ApiKeyAuthentication
{
    public const string Policy = "ApiKey";
    public const string Header = "X-Api-Key";
}

/// <param name="Name">Which system uses it.</param>
/// <param name="ExpiresOn">The last day (UTC) on which it works. Without it, it works until somebody deletes it.</param>
public sealed record CreateApiKeyRequest(string? Name, DateOnly? ExpiresOn = null);

/// <param name="Id">The key.</param>
/// <param name="Name">Which system uses it.</param>
/// <param name="Start">The first characters.</param>
/// <param name="CreatedAt">When it was added.</param>
/// <param name="ExpiresAt">When it stops working, or null.</param>
/// <param name="LastUsedAt">When it was used last, give or take a few minutes, or null.</param>
public sealed record ApiKeyResponse(
    Guid Id, string Name, string Start, DateTime CreatedAt, DateTime? ExpiresAt, DateTime? LastUsedAt);

/// <param name="ApiKey">What the list shows.</param>
/// <param name="Key">The key itself. Nobody can see it again.</param>
public sealed record CreatedApiKeyResponse(ApiKeyResponse ApiKey, string Key);

public interface IApiKeyService
{
    Task<IReadOnlyList<ApiKeyResponse>> ListAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Adds a key, or says why not. Call it in a transaction: it saves the other changes of the caller too, but only when it
    /// adds the key.
    /// </summary>
    Task<(CreatedApiKeyResponse? Created, string? Problem)> CreateAsync(
        CreateApiKeyRequest request, CancellationToken cancellationToken);

    /// <summary>Returns the name, or null when there is no such key. The key stops working at once.</summary>
    Task<string?> DeleteAsync(Guid id, CancellationToken cancellationToken);
}
