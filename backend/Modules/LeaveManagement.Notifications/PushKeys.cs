using System.Buffers.Text;
using System.Security.Cryptography;

namespace LeaveManagement.Notifications;

/// <summary>
/// The key with which this server shows the push services of the browsers who it is (VAPID, RFC 8292). Without one there are
/// no push messages.
/// </summary>
internal sealed class PushKeys
{
    private const int KeyLength = 32;
    private readonly ECParameters key;

    public PushKeys(IConfiguration configuration, ILogger<PushKeys> logger)
    {
        if (configuration["PUSH_PRIVATE_KEY"] is not { Length: > 0 } privateKey)
        {
            return;
        }

        Contact = configuration["PUSH_CONTACT"] is { Length: > 0 } contact ? contact : configuration["APP_BASE_URL"];
        // Apple refuses messages without one
        if (Contact?.StartsWith("mailto:", StringComparison.Ordinal) != true
            && Contact?.StartsWith("https://", StringComparison.Ordinal) != true)
        {
            logger.LogError("Push messages are off: PUSH_CONTACT needs mailto: and an email address, or an https:// address.");
            return;
        }

        try
        {
            var secret = Base64Url.DecodeFromChars(privateKey);
            using var ecdsa = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, D = secret });
            key = ecdsa.ExportParameters(includePrivateParameters: true);
            PublicKey = Base64Url.EncodeToString(ToBytes(key.Q));
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or ArgumentException)
        {
            // Not the exception, which could have a part of the key
            logger.LogError("Push messages are off: PUSH_PRIVATE_KEY is no key. Get one from scripts/push/generate-key.mjs.");
        }
    }

    /// <summary>What browsers need to subscribe. Null when push messages are off.</summary>
    public string? PublicKey { get; }

    public string? Contact { get; }

    public ECDsa OpenPrivateKey() => ECDsa.Create(key);

    /// <summary>The form in which push services and browsers send a public key.</summary>
    public static byte[] ToBytes(ECPoint point) => [4, .. point.X!, .. point.Y!];

    /// <exception cref="CryptographicException">It is no public key.</exception>
    public static ECDiffieHellmanPublicKey Read(byte[] publicKey)
    {
        if (publicKey.Length != 1 + KeyLength * 2 || publicKey[0] != 4)
        {
            throw new CryptographicException("The public key needs 65 bytes.");
        }

        try
        {
            using var ecdh = ECDiffieHellman.Create(new ECParameters
            {
                Curve = ECCurve.NamedCurves.nistP256,
                Q = new ECPoint { X = publicKey[1..(1 + KeyLength)], Y = publicKey[(1 + KeyLength)..] }
            });
            return ecdh.PublicKey;
        }
        catch (PlatformNotSupportedException ex)
        {
            // What Windows says when the point is not on the curve
            throw new CryptographicException("The public key is not on the curve.", ex);
        }
    }
}
