using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Configuration;

namespace CommonLibraries.Accounts.Settings;

/// <summary>Loads the certificate of <c>LoginSettings:KeyCertificate</c>.</summary>
internal static class KeyCertificate
{
    private const string Section = $"{LoginSettings.Section}:{nameof(LoginSettings.KeyCertificate)}";

    /// <summary>
    /// The certificate, or null without one. Read while services are registered, because Data Protection takes it only then. A
    /// file that is missing is reported with the other settings.
    /// </summary>
    /// <exception cref="InvalidOperationException">The file cannot be used.</exception>
    public static X509Certificate2? Load(IConfiguration configuration)
    {
        var settings = configuration.GetSection(Section).Get<KeyCertificateSettings>();
        if (!File.Exists(settings?.Path))
            return null;
        X509Certificate2 certificate;
        try
        {
            certificate = X509CertificateLoader.LoadPkcs12FromFile(settings.Path, settings.Password);
        }
        catch (CryptographicException ex)
        {
            throw new InvalidOperationException($"{Section} cannot be read. The file has to be a PKCS #12 file, and the password has to fit.", ex);
        }
        using var key = certificate.GetRSAPrivateKey();
        return key != null ? certificate : throw new InvalidOperationException($"{Section} needs a certificate with an RSA key, the private one included.");
    }
}
