using System.DirectoryServices.Protocols;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Text;
using CommonLibraries.Accounts.Authorization;
using CommonLibraries.Accounts.Services.Login.Directory;
using CommonLibraries.Accounts.Settings;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.Tests.Accounts.Login.Directory;

/// <summary>One of the two directories of compose.yaml, with a folder of its own for the entries of a test.</summary>
internal sealed class TestDirectory : IDisposable
{
    public const string AdminPassword = "CommonLibs_1";
    public const string Password = "Pässwörd_1";

    private const string Host = "127.0.0.1";
    private const int OpenLdapPort = 34500;
    private const int SambaPort = 34510;

    private static readonly Lazy<string> Authority = new(() => saveAuthority(OpenLdapPort + 1));

    private readonly LdapConnection _admin;
    private readonly DirectoryInfo? _trusted;

    public TestDirectory(DirectoryType type)
    {
        Type = type;
        Root = type == DirectoryType.OpenLdap ? "dc=example,dc=com" : "DC=ad,DC=example,DC=com";
        LdapRoot = $"OU=test-{Guid.NewGuid():N},{Root}";
        _admin = new LdapConnection(new LdapDirectoryIdentifier(Host, port(DirectoryEncryption.Ldaps), true, false),
            new NetworkCredential(adminName, AdminPassword), AuthType.Basic);
        _admin.SessionOptions.ProtocolVersion = 3;
        // Samba takes passwords only over an encrypted connection.
        _admin.SessionOptions.SecureSocketLayer = true;
        if (OperatingSystem.IsWindows())
            _admin.SessionOptions.VerifyServerCertificate = (_, _) => true;
        else
        {
            _trusted = new DirectoryCertificates(Authority.Value).WriteFolder();
            _admin.SessionOptions.TrustedCertificatesDirectory = _trusted.FullName;
            _admin.SessionOptions.StartNewTlsSessionContext();
        }
        WindowsLdapLock.Alone(() =>
        {
            _admin.Bind();
            return true;
        });
        add(LdapRoot, "organizationalUnit");
    }

    public DirectoryType Type { get; }

    /// <summary>The top of the directory.</summary>
    public string Root { get; }

    public string LdapRoot { get; }

    private string adminName => isActiveDirectory ? "administrator@ad.example.com" : $"cn=admin,{Root}";

    private bool isActiveDirectory => Type == DirectoryType.ActiveDirectory;

    public DirectoryLoginSettings Settings(DirectoryEncryption encryption = DirectoryEncryption.Ldaps) => new()
    {
        Enabled = true,
        Type = Type,
        Host = Host,
        Port = port(encryption),
        Encryption = encryption,
        CaCertificatesPath = Authority.Value,
        LdapRoot = LdapRoot,
        User = adminName,
        Password = AdminPassword
    };

    /// <summary>The services that an application would have, without the rest of the accounts.</summary>
    /// <param name="settings">The settings of the directory.</param>
    /// <param name="log">Receives the log.</param>
    /// <param name="windowsDomain">The domain of the login with a Windows account.</param>
    public static ServiceProvider Start(DirectoryLoginSettings settings, TestLog log, string? windowsDomain = null)
    {
        var services = new ServiceCollection().AddLogging(b => b.SetMinimumLevel(LogLevel.Debug).AddProvider(log));
        services.Configure<LoginSettings>(s => (s.Directory, s.Windows.Domain) = (settings, windowsDomain));
        services.AddSingleton(AppPermissions.Of(TestPermissionTree.Tree));
        services.AddDirectoryLogin();
        return services.BuildServiceProvider();
    }

    /// <summary>A name that no other test uses, short enough for Active Directory.</summary>
    public static string NewName(string start = "ada") => $"{start}-{Guid.NewGuid().ToString("N")[..8]}";

    /// <summary>Adds somebody who can sign in with <see cref="Password"/>.</summary>
    /// <returns>The distinguished name of the entry.</returns>
    public string AddPerson(string userName, string? commonName = null, params (string Name, string Value)[] more)
    {
        var name = $"CN={escaped(commonName ?? userName)},{LdapRoot}";
        var others = more.Select(a => new DirectoryAttribute(a.Name, a.Value));
        if (isActiveDirectory)
            add(name, "user", [new("sAMAccountName", userName), new("unicodePwd", Encoding.Unicode.GetBytes($"\"{Password}\"")),
                new("userAccountControl", "512"), .. others]);
        else
            add(name, "inetOrgPerson", [new("uid", userName), new("sn", "Test"), new("userPassword", Password), .. others]);
        return name;
    }

    /// <summary>The security identifier of an entry in Active Directory.</summary>
    public string SidOf(string entry)
    {
        var found = (SearchResponse)send(new SearchRequest(entry, "(objectClass=*)", SearchScope.Base, "objectSid"));
        var sid = (byte[])found.Entries[0].Attributes["objectSid"].GetValues(typeof(byte[]))[0];
        // The first two numbers are written in another way than the others.
        return $"S-{sid[0]}-{sid[7]}{string.Concat(Enumerable.Range(0, sid[1]).Select(i => $"-{BitConverter.ToUInt32(sid, 8 + 4 * i)}"))}";
    }

    /// <summary>Adds a group with one member.</summary>
    /// <returns>The distinguished name of the entry.</returns>
    public string AddGroup(string member, string? objectClass = null, string attribute = "member")
    {
        var name = $"CN={NewName("group")},{LdapRoot}";
        DirectoryAttribute[] more = objectClass == "posixGroup" ? [new("gidNumber", "5000")] : [];
        add(name, objectClass ?? (isActiveDirectory ? "group" : "groupOfNames"), [new(attribute, member), .. more]);
        return name;
    }

    /// <summary>Gives an attribute of an entry other values.</summary>
    public void Set(string entry, string attribute, params string[] values) =>
        send(new ModifyRequest(entry, DirectoryAttributeOperation.Replace, attribute, [.. values.Cast<object>()]));

    public void Disable(string person)
    {
        if (isActiveDirectory)
            Set(person, "userAccountControl", "514");
        else
            Set(person, "pwdAccountLockedTime", "000001010000Z");
    }

    /// <summary>Gives somebody another login name, and the entry another distinguished name.</summary>
    public void Rename(string person, string userName)
    {
        Set(person, isActiveDirectory ? "sAMAccountName" : "uid", userName);
        send(new ModifyDNRequest(person, LdapRoot, $"CN={userName}"));
    }

    public void Delete(string entry) => send(new DeleteRequest(entry));

    public void Dispose()
    {
        var entries = (SearchResponse)send(new SearchRequest(LdapRoot, "(objectClass=*)", SearchScope.OneLevel, "cn"));
        foreach (SearchResultEntry entry in entries.Entries)
            Delete(entry.DistinguishedName);
        Delete(LdapRoot);
        _admin.Dispose();
        _trusted?.Delete(recursive: true);
    }

    private DirectoryResponse send(DirectoryRequest request) => WindowsLdapLock.Together(() => _admin.SendRequest(request));

    private int port(DirectoryEncryption encryption) =>
        (isActiveDirectory ? SambaPort : OpenLdapPort) + (encryption == DirectoryEncryption.Ldaps ? 1 : 0);

    private void add(string name, string objectClass, params DirectoryAttribute[] attributes)
    {
        var request = new AddRequest(name, objectClass);
        request.Attributes.AddRange(attributes);
        send(request);
    }

    private static string escaped(string value) =>
        string.Concat(value.Select(c => c is ',' or '+' or '"' or '\\' or '<' or '>' or ';' or '#' ? $"\\{c}" : $"{c}"));

    /// <summary>The servers send the certificate of their authority too, so no file has to come out of the containers.</summary>
    private static string saveAuthority(int port)
    {
        string? authority = null;
        using var client = new TcpClient(Host, port);
        using var stream = new SslStream(client.GetStream(), false, (_, _, chain, _) =>
        {
            authority = chain!.ChainPolicy.ExtraStore.Single(c => c.Subject == c.Issuer).ExportCertificatePem();
            return true;
        });
        stream.AuthenticateAsClient(Host);
        var file = Path.Combine(System.IO.Directory.CreateTempSubdirectory().FullName, "authority.pem");
        File.WriteAllText(file, authority);
        return file;
    }
}
