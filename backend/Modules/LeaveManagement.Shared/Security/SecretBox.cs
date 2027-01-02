using System.Security.Cryptography;
using System.Text;

namespace LeaveManagement.Shared.Security;

/// <summary>Encrypts secrets that the database keeps, so that a copy of the database alone does not reveal them.</summary>
public sealed class SecretBox(IConfiguration configuration)
{
    /// <summary>The fallback is only for local environments: the API does not start with it anywhere else.</summary>
    public static string JwtSecretOf(IConfiguration configuration)
    {
        return configuration["JWT_SECRET"] ?? "your-super-secret-key-minimum-32-characters";
    }

    /// <param name="secret">What nobody may read.</param>
    /// <param name="purpose">Another purpose has another key.</param>
    /// <param name="owner">The row, so that a secret copied to another row does not work there.</param>
    public string Encrypt(byte[] secret, string purpose, Guid owner)
    {
        var nonce = RandomNumberGenerator.GetBytes(AesGcm.NonceByteSizes.MaxSize);
        var tag = new byte[AesGcm.TagByteSizes.MaxSize];
        var encrypted = new byte[secret.Length];
        using var aes = new AesGcm(Key(purpose), tag.Length);
        aes.Encrypt(nonce, secret, encrypted, tag, owner.ToByteArray());
        return Convert.ToBase64String([.. nonce, .. tag, .. encrypted]);
    }

    /// <summary>Null when it was encrypted with another key, or for another owner.</summary>
    public byte[]? Decrypt(string text, string purpose, Guid owner)
    {
        var bytes = Convert.FromBase64String(text).AsSpan();
        var nonce = bytes[..AesGcm.NonceByteSizes.MaxSize];
        var tag = bytes[nonce.Length..][..AesGcm.TagByteSizes.MaxSize];
        var encrypted = bytes[(nonce.Length + tag.Length)..];
        var secret = new byte[encrypted.Length];
        try
        {
            using var aes = new AesGcm(Key(purpose), tag.Length);
            aes.Decrypt(nonce, encrypted, tag, secret, owner.ToByteArray());
            return secret;
        }
        catch (AuthenticationTagMismatchException)
        {
            return null;
        }
    }

    private byte[] Key(string purpose)
    {
        var key = configuration["TWO_FACTOR_KEY"] is { Length: > 0 } own ? own : JwtSecretOf(configuration);
        return HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(key), 32, info: Encoding.UTF8.GetBytes(purpose));
    }
}
