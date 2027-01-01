using System.Security.Cryptography;
using System.Text;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Identity.Domain;
using LeaveManagement.Shared.Data;

namespace LeaveManagement.Identity;

/// <summary>A second step at sign-in with the code of an authenticator app, for users who turn it on.</summary>
internal sealed class TwoFactorService(
    IAuthRepository repository,
    ITransactionRunner transactions,
    IConfiguration configuration,
    ILogger<TwoFactorService> logger)
{
    private const string Issuer = "Leave Management";
    private const int SecretBytes = 20;
    private const int RecoveryCodeCount = 8;

    public async Task<TwoFactorStatusResponse> GetStatusAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await repository.FindUserByIdAsync(userId, cancellationToken);
        return user?.TwoFactorEnabledAt is null
            ? new TwoFactorStatusResponse(false, 0)
            : new TwoFactorStatusResponse(true, await repository.CountRecoveryCodesAsync(userId, cancellationToken));
    }

    /// <summary>A new secret for the app, which counts only after <see cref="EnableAsync"/>.</summary>
    public async Task<(TwoFactorSetupResponse? Setup, TwoFactorProblem? Problem)> SetUpAsync(
        Guid userId,
        string? currentPassword,
        CancellationToken cancellationToken)
    {
        var user = await repository.FindUserByIdAsync(userId, cancellationToken);
        if (user is null || !HasPassword(user, currentPassword))
        {
            return (null, TwoFactorProblem.WrongPassword);
        }

        if (user.TwoFactorEnabledAt is not null)
        {
            return (null, TwoFactorProblem.AlreadyOn);
        }

        var secret = RandomNumberGenerator.GetBytes(SecretBytes);
        user.TwoFactorSecret = Encrypt(secret, userId);
        await repository.SaveChangesAsync(cancellationToken);

        var key = Totp.Base32(secret);
        var issuer = Uri.EscapeDataString(Issuer);
        return (new TwoFactorSetupResponse(
            key, $"otpauth://totp/{issuer}:{Uri.EscapeDataString(user.Username)}?secret={key}&issuer={issuer}"), null);
    }

    /// <summary>Turns it on when the app shows the right code, and returns the recovery codes, or null.</summary>
    public async Task<IReadOnlyList<string>?> EnableAsync(Guid userId, string? code, CancellationToken cancellationToken)
    {
        var user = await repository.FindUserByIdAsync(userId, cancellationToken);
        var now = DateTime.UtcNow;
        if (user is not { TwoFactorEnabledAt: null, TwoFactorSecret: { } secret } || FindStep(user, code, now) is not { } step)
        {
            return null;
        }

        string[] codes = [.. Enumerable.Range(0, RecoveryCodeCount).Select(_ => NewRecoveryCode())];
        return await transactions.RunAsync(async token =>
        {
            if (!await repository.TryEnableTwoFactorAsync(userId, secret, step, now, token))
            {
                return null;
            }

            await repository.ReplaceRecoveryCodesAsync(userId, [.. codes.Select(HashRecoveryCode)], token);
            return codes;
        }, cancellationToken);
    }

    /// <summary>Somebody with a stolen session has neither the password nor the code. Wrong codes lock the account.</summary>
    public async Task<TwoFactorProblem?> DisableAsync(
        Guid userId,
        string? currentPassword,
        string? code,
        CancellationToken cancellationToken)
    {
        var user = await repository.FindUserByIdAsync(userId, cancellationToken);
        if (user is null || !HasPassword(user, currentPassword))
        {
            return TwoFactorProblem.WrongPassword;
        }

        var now = DateTime.UtcNow;
        if (user.LockoutEndUtc > now)
        {
            return TwoFactorProblem.WrongCode;
        }

        if (user.TwoFactorEnabledAt is not null && !await VerifyAsync(user, code, cancellationToken))
        {
            AuthService.CountFailure(user, now, configuration);
            await repository.SaveChangesAsync(cancellationToken);
            return TwoFactorProblem.WrongCode;
        }

        await repository.RemoveTwoFactorAsync(userId, cancellationToken);
        return null;
    }

    /// <summary>For a user who lost both the phone and the recovery codes.</summary>
    public async Task<bool> ResetAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (!await repository.RemoveTwoFactorAsync(userId, cancellationToken))
        {
            return false;
        }

        logger.LogWarning("HR turned off the two-step sign-in of user {UserId}.", userId);
        return true;
    }

    /// <summary>Uses up a code of the app or a recovery code. Of simultaneous calls with the same one only one succeeds.</summary>
    public async Task<bool> VerifyAsync(User user, string? code, CancellationToken cancellationToken)
    {
        if (FindStep(user, code, DateTime.UtcNow) is { } step)
        {
            return await repository.TryUseTwoFactorStepAsync(user.Id, step, cancellationToken);
        }

        return !string.IsNullOrWhiteSpace(code)
            && await repository.TryUseRecoveryCodeAsync(user.Id, HashRecoveryCode(code), cancellationToken);
    }

    private long? FindStep(User user, string? code, DateTime now)
    {
        // Apps show the digits in two groups
        var digits = code?.Replace(" ", string.Empty);
        return digits is { Length: 6 } && user.TwoFactorSecret is { } encrypted && Decrypt(encrypted, user.Id) is { } secret
            ? Totp.FindStep(secret, digits, now)
            : null;
    }

    private static bool HasPassword(User user, string? password)
    {
        return !string.IsNullOrEmpty(password) && BCrypt.Net.BCrypt.Verify(password, user.PasswordHash);
    }

    private static string NewRecoveryCode()
    {
        // 50 random bits: nobody can guess them, so a fast hash is enough
        var text = Totp.Base32(RandomNumberGenerator.GetBytes(7));
        return $"{text[..5]}-{text[5..10]}";
    }

    private static string HashRecoveryCode(string code)
    {
        var normalized = code.Replace("-", string.Empty).Replace(" ", string.Empty).ToUpperInvariant();
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
    }

    private string Encrypt(byte[] secret, Guid userId)
    {
        var nonce = RandomNumberGenerator.GetBytes(AesGcm.NonceByteSizes.MaxSize);
        var tag = new byte[AesGcm.TagByteSizes.MaxSize];
        var encrypted = new byte[secret.Length];
        using var aes = new AesGcm(Key(), tag.Length);
        // With the user, so a secret copied to another user does not work
        aes.Encrypt(nonce, secret, encrypted, tag, userId.ToByteArray());
        return Convert.ToBase64String([.. nonce, .. tag, .. encrypted]);
    }

    private byte[]? Decrypt(string text, Guid userId)
    {
        var bytes = Convert.FromBase64String(text).AsSpan();
        var nonce = bytes[..AesGcm.NonceByteSizes.MaxSize];
        var tag = bytes[nonce.Length..][..AesGcm.TagByteSizes.MaxSize];
        var encrypted = bytes[(nonce.Length + tag.Length)..];
        var secret = new byte[encrypted.Length];
        try
        {
            using var aes = new AesGcm(Key(), tag.Length);
            aes.Decrypt(nonce, encrypted, tag, secret, userId.ToByteArray());
            return secret;
        }
        catch (AuthenticationTagMismatchException)
        {
            logger.LogError("The two-step secret of user {UserId} was encrypted with another TWO_FACTOR_KEY.", userId);
            return null;
        }
    }

    private byte[] Key()
    {
        var key = configuration["TWO_FACTOR_KEY"] is { Length: > 0 } own ? own : TokenService.SecretOf(configuration);
        return HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(key), 32, info: "two-factor"u8.ToArray());
    }
}

internal enum TwoFactorProblem
{
    WrongPassword,
    WrongCode,
    AlreadyOn
}
