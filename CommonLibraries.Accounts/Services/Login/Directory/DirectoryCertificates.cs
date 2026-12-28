using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace CommonLibraries.Accounts.Services.Login.Directory;

/// <summary>The private authorities of <c>LoginSettings:Directory:CaCertificatesPath</c>.</summary>
internal sealed class DirectoryCertificates
{
    private const string ServerAuthentication = "1.3.6.1.5.5.7.3.1";

    private readonly X509Certificate2[] _authorities;

    /// <param name="path">A file, or a folder with files, in the PEM format.</param>
    /// <exception cref="DirectoryFailureException">There is no certificate.</exception>
    public DirectoryCertificates(string path)
    {
        var found = new X509Certificate2Collection();
        try
        {
            foreach (var file in System.IO.Directory.Exists(path) ? System.IO.Directory.GetFiles(path) : [path])
                found.ImportFromPemFile(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            throw new DirectoryFailureException($"LoginSettings:Directory:CaCertificatesPath cannot be read: {ex.Message}", settingsAreWrong: true, ex);
        }
        _authorities = [.. found.DistinctBy(c => c.Thumbprint)];
        if (_authorities.Length == 0)
            throw new DirectoryFailureException($"LoginSettings:Directory:CaCertificatesPath has no certificate in the PEM format: {path}.",
                settingsAreWrong: true);
    }

    /// <summary>
    /// Checks the certificate of a server. Windows asks for this: it knows only the authorities of the computer, and it leaves
    /// the whole check to the one who asks for other ones, the name included.
    /// </summary>
    public bool Accept(X509Certificate2 certificate, string server)
    {
        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.AddRange(_authorities);
        chain.ChainPolicy.ApplicationPolicy.Add(new Oid(ServerAuthentication));
        // A private authority often publishes no list of revoked certificates, and a download could take longer than the timeout.
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.ChainPolicy.DisableCertificateDownloads = true;
        return chain.Build(certificate) && certificate.MatchesHostname(server);
    }

    /// <summary>
    /// Writes them into a new folder for libldap, with the names that it looks for when it was built with OpenSSL. With GnuTLS it
    /// reads all files.
    /// </summary>
    /// <returns>The folder; the caller deletes it.</returns>
    public DirectoryInfo WriteFolder()
    {
        var folder = System.IO.Directory.CreateTempSubdirectory("ldap-ca-");
        foreach (var sameName in _authorities.GroupBy(CertificateNameHash.Of))
            foreach (var (number, authority) in sameName.Index())
                File.WriteAllText(Path.Combine(folder.FullName, $"{sameName.Key}.{number}"), authority.ExportCertificatePem());
        return folder;
    }
}
