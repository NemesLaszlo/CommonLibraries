using System.Security.Cryptography;
using System.Text;

namespace CommonLibraries;

/// <summary>
/// Encrypts short texts, such as a password in a settings table, with AES-256-GCM. The result is different every time, and
/// a changed text is detected when it is decrypted.
/// </summary>
public static class EncryptExtensions
{
    private const byte Version = 1;
    private const int SaltSize = 16;
    private const int KeySize = 32;
    private const int ShortestSecret = 16;
    private static readonly int nonceSize = AesGcm.NonceByteSizes.MaxSize;
    private static readonly int tagSize = AesGcm.TagByteSizes.MaxSize;
    private static readonly byte[] purpose = "CommonLibraries.Encrypt"u8.ToArray();

    /// <summary>Encrypts a text. Null and empty texts are returned as they are.</summary>
    /// <param name="text">The text to encrypt.</param>
    /// <param name="secret">
    /// A random secret of at least 16 characters, for example from <c>openssl rand -base64 32</c>. Not a password that
    /// someone chose: the key is derived from it quickly, without slowing down an attacker who guesses.
    /// </param>
    /// <returns>Base64 of the version, salt, nonce, tag and encrypted text.</returns>
    public static string Encrypt(this string text, string secret)
    {
        if (string.IsNullOrEmpty(text))
            return text;
        var plain = Encoding.UTF8.GetBytes(text);
        var result = new byte[1 + SaltSize + nonceSize + tagSize + plain.Length];
        result[0] = Version;
        var (salt, nonce, tag, cipher) = split(result);
        RandomNumberGenerator.Fill(salt.Span);
        RandomNumberGenerator.Fill(nonce.Span);
        using var aes = new AesGcm(deriveKey(secret, salt.Span), tagSize);
        aes.Encrypt(nonce.Span, plain, cipher.Span, tag.Span, result.AsSpan(0, 1));
        return Convert.ToBase64String(result);
    }

    /// <summary>Decrypts a text from <see cref="Encrypt"/>. Null and empty texts are returned as they are.</summary>
    /// <exception cref="CryptographicException">The secret is another one, or the text was not made by <see cref="Encrypt"/>.</exception>
    public static string Decrypt(this string encryptedText, string secret)
    {
        if (string.IsNullOrEmpty(encryptedText))
            return encryptedText;
        var data = new byte[encryptedText.Length];
        if (!Convert.TryFromBase64String(encryptedText, data, out var length)
            || length <= 1 + SaltSize + nonceSize + tagSize || data[0] != Version)
            throw new CryptographicException("The text was not made by Encrypt.");
        var (salt, nonce, tag, cipher) = split(data.AsMemory(0, length));
        var plain = new byte[cipher.Length];
        using var aes = new AesGcm(deriveKey(secret, salt.Span), tagSize);
        aes.Decrypt(nonce.Span, cipher.Span, tag.Span, plain, data.AsSpan(0, 1));
        return Encoding.UTF8.GetString(plain);
    }

    private static (Memory<byte> Salt, Memory<byte> Nonce, Memory<byte> Tag, Memory<byte> Cipher) split(Memory<byte> data)
    {
        var rest = data[1..];
        return (rest[..SaltSize], rest.Slice(SaltSize, nonceSize), rest.Slice(SaltSize + nonceSize, tagSize),
            rest[(SaltSize + nonceSize + tagSize)..]);
    }

    private static byte[] deriveKey(string secret, ReadOnlySpan<byte> salt)
    {
        ArgumentNullException.ThrowIfNull(secret);
        if (secret.Length < ShortestSecret)
            throw new ArgumentException($"The secret must have at least {ShortestSecret} characters.", nameof(secret));
        return HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(secret), KeySize, salt.ToArray(), purpose);
    }
}
