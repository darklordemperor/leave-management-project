using System.Buffers.Binary;
using System.Security.Cryptography;

namespace LeaveManagement.Notifications;

/// <summary>Encrypts a message so that only the browser can read it, and not its push service (RFC 8291).</summary>
internal static class PushEncryption
{
    private const int SaltLength = 16;

    /// <summary>The smallest that every browser accepts is 4096, with the tag and the delimiter in it.</summary>
    private const int RecordSize = 4096;

    public const int MaxTextLength = RecordSize - 16 - 1;

    public static byte[] Encrypt(byte[] text, byte[] browserKey, byte[] browserSecret)
    {
        using var ownKey = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        return Encrypt(text, browserKey, browserSecret, ownKey, RandomNumberGenerator.GetBytes(SaltLength));
    }

    /// <param name="text">What the browser gets.</param>
    /// <param name="browserKey">p256dh of the subscription.</param>
    /// <param name="browserSecret">auth of the subscription.</param>
    /// <param name="ownKey">Only for this message.</param>
    /// <param name="salt">Only for this message.</param>
    internal static byte[] Encrypt(
        byte[] text, byte[] browserKey, byte[] browserSecret, ECDiffieHellman ownKey, byte[] salt)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(text.Length, MaxTextLength);
        var ownPublicKey = PushKeys.ToBytes(ownKey.ExportParameters(includePrivateParameters: false).Q);
        using var browser = PushKeys.Read(browserKey);
        var input = HKDF.DeriveKey(
            HashAlgorithmName.SHA256,
            ownKey.DeriveRawSecretAgreement(browser),
            32,
            browserSecret,
            [.. "WebPush: info\0"u8, .. browserKey, .. ownPublicKey]);
        var key = HKDF.DeriveKey(HashAlgorithmName.SHA256, input, 16, salt, "Content-Encoding: aes128gcm\0"u8.ToArray());
        var nonce = HKDF.DeriveKey(HashAlgorithmName.SHA256, input, 12, salt, "Content-Encoding: nonce\0"u8.ToArray());

        // The 2 says that this record is the last one
        byte[] padded = [.. text, 2];
        var encrypted = new byte[padded.Length];
        var tag = new byte[16];
        using var aes = new AesGcm(key, tag.Length);
        aes.Encrypt(nonce, padded, encrypted, tag);

        var recordSize = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(recordSize, RecordSize);
        return [.. salt, .. recordSize, (byte)ownPublicKey.Length, .. ownPublicKey, .. encrypted, .. tag];
    }
}
