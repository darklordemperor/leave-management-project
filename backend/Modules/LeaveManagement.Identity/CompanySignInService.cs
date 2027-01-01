using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Identity.Domain;
using Microsoft.IdentityModel.Tokens;

namespace LeaveManagement.Identity;

/// <summary>How the way back from the provider ended.</summary>
/// <param name="Problem">A code for the page, or null when it worked.</param>
/// <param name="WasLinking">Whether the user was signed in and wanted to connect the account.</param>
/// <param name="Tokens">For who signed in.</param>
internal sealed record CompanySignInOutcome(string? Problem, bool WasLinking = false, AuthResult? Tokens = null);

/// <summary>
/// Sign-in with an account of the company, for users who connected theirs. Nobody gets a user this way: HR invites people,
/// and they connect the account after they registered.
/// </summary>
internal sealed class CompanySignInService(
    CompanyIdentityProvider provider,
    IAuthRepository repository,
    AuthService authService,
    IConfiguration configuration,
    ILogger<CompanySignInService> logger)
{
    public const string Failed = "COMPANY_SIGN_IN_FAILED";
    public const string NotLinked = "COMPANY_ACCOUNT_NOT_LINKED";
    public const string InUse = "COMPANY_ACCOUNT_IN_USE";
    public const string Deactivated = "ACCOUNT_DEACTIVATED";
    public static readonly TimeSpan ValidFor = TimeSpan.FromMinutes(10);

    private static readonly byte[] Purpose = "company-sign-in"u8.ToArray();

    /// <summary>What the browser keeps until it comes back. Encrypted, so no instance has to remember it.</summary>
    private sealed record Attempt(string State, string Nonce, string Verifier, Guid? UserId, DateTime ExpiresAt);

    public CompanySignInResponse GetSettings() => new(provider.IsEnabled, provider.Name);

    /// <param name="userId">Who wants to connect an account, or null to sign in.</param>
    /// <param name="cancellationToken">Ends the work.</param>
    /// <returns>Where to go and the text for the cookie, or null when the provider does not answer.</returns>
    public async Task<(string Url, string Cookie)?> StartAsync(Guid? userId, CancellationToken cancellationToken)
    {
        if (!provider.IsEnabled)
        {
            return null;
        }

        var attempt = new Attempt(NewSecret(), NewSecret(), NewSecret(), userId, DateTime.UtcNow + ValidFor);
        return await provider.CreateUrlAsync(attempt.State, attempt.Nonce, attempt.Verifier, cancellationToken) is { } url
            ? (url, Seal(attempt))
            : null;
    }

    public async Task<CompanySignInOutcome> FinishAsync(
        string? cookie,
        string? state,
        string? code,
        ClientInfo client,
        CancellationToken cancellationToken)
    {
        // Without the cookie of this browser, somebody may have sent the user a link to sign in as somebody else
        if (!provider.IsEnabled
            || Open(cookie) is not { } attempt
            || attempt.ExpiresAt <= DateTime.UtcNow
            || string.IsNullOrEmpty(state)
            || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(state), Encoding.UTF8.GetBytes(attempt.State)))
        {
            return new CompanySignInOutcome(Failed);
        }

        var isLinking = attempt.UserId is not null;
        if (string.IsNullOrEmpty(code)
            || await provider.RedeemAsync(code, attempt.Nonce, attempt.Verifier, cancellationToken) is not { } identity)
        {
            return new CompanySignInOutcome(Failed, isLinking);
        }

        if (attempt.UserId is { } userId)
        {
            return new CompanySignInOutcome(await LinkAsync(userId, identity, cancellationToken), WasLinking: true);
        }

        var (tokens, problem) = await authService.SignInWithCompanyAccountAsync(identity, client, cancellationToken);
        return new CompanySignInOutcome(problem, Tokens: tokens);
    }

    public async Task<CompanyAccountResponse?> FindAsync(Guid userId, CancellationToken cancellationToken)
    {
        return await repository.FindCompanyAccountAsync(userId, cancellationToken) is { } account
            ? new CompanyAccountResponse(account.Email, account.LinkedAt)
            : null;
    }

    public Task<bool> UnlinkAsync(Guid userId, CancellationToken cancellationToken)
    {
        return repository.DeleteCompanyAccountAsync(userId, cancellationToken);
    }

    private async Task<string?> LinkAsync(Guid userId, CompanyIdentity identity, CancellationToken cancellationToken)
    {
        if (await repository.FindUserByIdAsync(userId, cancellationToken) is not { IsActive: true })
        {
            return Failed;
        }

        var saved = await repository.TrySaveCompanyAccountAsync(
            new CompanyAccount
            {
                UserId = userId,
                Issuer = identity.Issuer,
                Subject = identity.Subject,
                Email = identity.Email is { Length: <= 254 } email ? email : null,
                LinkedAt = DateTime.UtcNow
            },
            cancellationToken);
        if (!saved)
        {
            return InUse;
        }

        logger.LogInformation("User {UserId} connected a company account.", userId);
        return null;
    }

    private static string NewSecret() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));

    private string Seal(Attempt attempt)
    {
        var text = JsonSerializer.SerializeToUtf8Bytes(attempt);
        var nonce = RandomNumberGenerator.GetBytes(AesGcm.NonceByteSizes.MaxSize);
        var tag = new byte[AesGcm.TagByteSizes.MaxSize];
        var encrypted = new byte[text.Length];
        using var aes = new AesGcm(Key(), tag.Length);
        aes.Encrypt(nonce, text, encrypted, tag);
        return Base64UrlEncoder.Encode([.. nonce, .. tag, .. encrypted]);
    }

    private Attempt? Open(string? cookie)
    {
        var overhead = AesGcm.NonceByteSizes.MaxSize + AesGcm.TagByteSizes.MaxSize;
        try
        {
            var bytes = Base64UrlEncoder.DecodeBytes(cookie ?? "").AsSpan();
            if (bytes.Length <= overhead)
            {
                return null;
            }

            var text = new byte[bytes.Length - overhead];
            using var aes = new AesGcm(Key(), AesGcm.TagByteSizes.MaxSize);
            aes.Decrypt(
                bytes[..AesGcm.NonceByteSizes.MaxSize],
                bytes[overhead..],
                bytes[AesGcm.NonceByteSizes.MaxSize..overhead],
                text);
            return JsonSerializer.Deserialize<Attempt>(text);
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            return null;
        }
    }

    private byte[] Key()
    {
        return HKDF.DeriveKey(
            HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(TokenService.SecretOf(configuration)), 32, info: Purpose);
    }
}
