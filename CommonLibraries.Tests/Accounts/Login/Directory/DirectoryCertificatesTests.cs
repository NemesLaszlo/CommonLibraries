using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using CommonLibraries.Accounts.Services.Login.Directory;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Tests.Accounts.Login.Directory;

public class DirectoryCertificatesTests
{
    private const string ServerAuthentication = "1.3.6.1.5.5.7.3.1";
    private const string ClientAuthentication = "1.3.6.1.5.5.7.3.2";

    private DirectoryInfo _folder = null!;

    [SetUp]
    public void Start() => _folder = System.IO.Directory.CreateTempSubdirectory();

    [TearDown]
    public void Stop() => _folder.Delete(recursive: true);

    // The expected values are from "openssl x509 -hash". .NET writes the parts of a name in the other order.
    [TestCase("CN=Test authority, O=CommonLibraries Tests", "21848e08")]
    [TestCase("CN=ÁRVÍZ Root CA, O=\"  Példa   Kft.  \", C=HU", "4f0029fe")]
    [TestCase("CN=example-DC1-CA, DC=example, DC=com", "2d578600")]
    public void A_file_gets_the_name_that_OpenSSL_looks_for(string name, string expected)
    {
        using var authority = authorityOf(name);
        var folder = new DirectoryCertificates(save(authority)).WriteFolder();
        try
        {
            Assert.That(folder.GetFiles().Select(f => f.Name), Is.EqualTo(new[] { expected + ".0" }));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [TestCase("dc.example.com", ServerAuthentication, 10, true)]
    [TestCase("other.example.com", ServerAuthentication, 10, false)]
    [TestCase("dc.example.com", ClientAuthentication, 10, false)]
    [TestCase("dc.example.com", ServerAuthentication, -1, false)]
    public void A_server_needs_a_valid_certificate_for_its_name(string server, string purpose, int days, bool accepted)
    {
        using var authority = authorityOf("CN=Authority");
        using var certificate = certificateFrom(authority, purpose, days);
        Assert.That(new DirectoryCertificates(save(authority)).Accept(certificate, server), Is.EqualTo(accepted));
    }

    [Test]
    public void Another_authority_with_the_same_name_does_not_count()
    {
        using var authority = authorityOf("CN=Authority");
        using var stranger = authorityOf("CN=Authority");
        using var certificate = certificateFrom(stranger, ServerAuthentication, 10);
        Assert.That(new DirectoryCertificates(save(authority)).Accept(certificate, "dc.example.com"), Is.False);
    }

    [Test]
    public void A_folder_can_hold_several_authorities()
    {
        using var first = authorityOf("CN=Authority");
        using var second = authorityOf("CN=Authority");
        save(first);
        save(second);
        using var certificate = certificateFrom(second, ServerAuthentication, 10);
        var certificates = new DirectoryCertificates(_folder.FullName);
        var folder = certificates.WriteFolder();
        try
        {
            Assert.That(certificates.Accept(certificate, "dc.example.com"), Is.True);
            Assert.That(folder.GetFiles(), Has.Length.EqualTo(2));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Test]
    public async Task A_path_without_certificates_stops_the_start()
    {
        await using var database = new AccountsDatabase();
        var settings = new Dictionary<string, string?>
        {
            ["Directory:Enabled"] = "true",
            ["Directory:Host"] = "localhost",
            ["Directory:LdapRoot"] = "DC=example",
            ["Directory:User"] = "reader",
            ["Directory:Password"] = "hidden",
            ["Directory:CaCertificatesPath"] = _folder.FullName
        };
        Assert.That(() => AccountsTestApp.StartAsync(database, settings, accounts: a => a.AllowCompanyLogins()),
            Throws.InstanceOf<OptionsValidationException>().With.Message.Contains("LoginSettings:Directory:CaCertificatesPath"));
    }

    private string save(X509Certificate2 certificate)
    {
        var file = Path.Combine(_folder.FullName, certificate.Thumbprint + ".pem");
        File.WriteAllText(file, certificate.ExportCertificatePem());
        return file;
    }

    private static X509Certificate2 authorityOf(string name)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest(name, key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        return request.CreateSelfSigned(DateTimeOffset.Now.AddDays(-20), DateTimeOffset.Now.AddDays(20));
    }

    private static X509Certificate2 certificateFrom(X509Certificate2 authority, string purpose, int days)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=Server", key, HashAlgorithmName.SHA256);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("dc.example.com");
        request.CertificateExtensions.Add(names.Build());
        // Tells authorities with the same name apart.
        request.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(authority, true, false));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(purpose)], false));
        return request.Create(authority, DateTimeOffset.Now.AddDays(-10), DateTimeOffset.Now.AddDays(days), [1, 2, 3]);
    }
}
