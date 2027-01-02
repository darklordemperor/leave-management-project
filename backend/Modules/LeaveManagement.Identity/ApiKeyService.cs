using System.Security.Cryptography;
using System.Text;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Identity.Domain;

namespace LeaveManagement.Identity;

internal sealed class ApiKeyService(IApiKeyRepository repository) : IApiKeyService
{
    public const string InvalidName = "The key needs a name of up to 100 characters";
    public const string InvalidExpiry = "The last day of the key must not be over yet";
    public static readonly string TooMany = $"There can be at most {ApiKey.MaxCount} keys";

    /// <summary>So that people and scanners for secrets recognize it.</summary>
    private const string Prefix = "leave_";

    private static readonly TimeSpan UsedInterval = TimeSpan.FromMinutes(5);

    public async Task<IReadOnlyList<ApiKeyResponse>> ListAsync(CancellationToken cancellationToken)
    {
        return [.. (await repository.ListAsync(cancellationToken)).Select(ToResponse)];
    }

    public async Task<(CreatedApiKeyResponse? Created, string? Problem)> CreateAsync(
        CreateApiKeyRequest request,
        CancellationToken cancellationToken)
    {
        var name = request.Name?.Trim() ?? string.Empty;
        if (name.Length is 0 or > ApiKey.MaxNameLength)
        {
            return (null, InvalidName);
        }

        var now = DateTime.UtcNow;
        if (request.ExpiresOn < DateOnly.FromDateTime(now) || request.ExpiresOn == DateOnly.MaxValue)
        {
            return (null, InvalidExpiry);
        }

        if (await repository.LockAndCountAsync(cancellationToken) >= ApiKey.MaxCount)
        {
            return (null, TooMany);
        }

        var key = Prefix + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        var saved = new ApiKey
        {
            Id = Guid.CreateVersion7(),
            Name = name,
            KeyHash = Hash(key),
            Start = key[..(Prefix.Length + 6)],
            CreatedAt = now,
            ExpiresAt = request.ExpiresOn?.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)
        };
        await repository.AddAsync(saved, cancellationToken);
        return (new CreatedApiKeyResponse(ToResponse(saved), key), null);
    }

    public Task<string?> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        return repository.DeleteAsync(id, cancellationToken);
    }

    /// <summary>The name of the system, or null when the key does not work.</summary>
    public async Task<string?> SignInAsync(string key, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        if (await repository.FindValidAsync(Hash(key), now, cancellationToken) is not { } found)
        {
            return null;
        }

        if (found.LastUsedAt is null || found.LastUsedAt <= now - UsedInterval)
        {
            await repository.MarkUsedAsync(found.Id, now, now - UsedInterval, cancellationToken);
        }

        return found.Name;
    }

    /// <summary>A key is random and long, so unlike a password it needs no slow hash.</summary>
    private static string Hash(string key) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));

    private static ApiKeyResponse ToResponse(ApiKey key)
    {
        return new ApiKeyResponse(key.Id, key.Name, key.Start, key.CreatedAt, key.ExpiresAt, key.LastUsedAt);
    }
}
