using System.Security.Cryptography;

namespace CommonLibraries.Tests.Core;

public class EncryptExtensionsTests
{
    private const string Secret = "a secret for the tests only";

    [TestCase("x")]
    [TestCase("pässwörd €")]
    [TestCase("a longer text that needs more than one block of the cipher")]
    public void Decrypt_returns_the_encrypted_text(string text) =>
        Assert.That(text.Encrypt(Secret).Decrypt(Secret), Is.EqualTo(text));

    [Test]
    public void The_same_text_is_encrypted_differently_every_time() =>
        Assert.That(Enumerable.Range(0, 20).Select(_ => "text".Encrypt(Secret)), Is.Unique);

    [Test]
    public void Another_secret_does_not_decrypt()
    {
        var encrypted = "text".Encrypt(Secret);
        Assert.That(() => encrypted.Decrypt("another secret, just as long"), Throws.InstanceOf<CryptographicException>());
    }

    [Test]
    public void Every_changed_byte_is_noticed()
    {
        var bytes = Convert.FromBase64String("text".Encrypt(Secret));
        for (var i = 0; i < bytes.Length; i++)
        {
            var changed = (byte[])bytes.Clone();
            changed[i] ^= 1;
            Assert.That(() => Convert.ToBase64String(changed).Decrypt(Secret), Throws.InstanceOf<CryptographicException>(), $"byte {i}");
        }
    }

    [TestCase("not base64 at all!")]
    [TestCase("AQID")]
    public void A_text_that_was_not_encrypted_is_refused(string text) =>
        Assert.That(() => text.Decrypt(Secret), Throws.InstanceOf<CryptographicException>());

    [Test]
    public void Empty_texts_stay_empty() => Assert.Multiple(() =>
    {
        Assert.That("".Encrypt(Secret), Is.Empty);
        Assert.That("".Decrypt(Secret), Is.Empty);
    });

    [Test]
    public void A_short_secret_is_refused() => Assert.That(() => "text".Encrypt("too short"), Throws.ArgumentException);

    // Stored values must stay readable in later versions of the library. This one was made by another implementation.
    [Test]
    public void A_value_of_version_1_can_be_decrypted() => Assert.That(
        "AQABAgMEBQYHCAkKCwwNDg9kZWZnaGlqa2xtbm96h0GeJij6huXcPdit3Niq0lOQg7TJe28t3abI"
            .Decrypt(Secret), Is.EqualTo("stored value"));
}
