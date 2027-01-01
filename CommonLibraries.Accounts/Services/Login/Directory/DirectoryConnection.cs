using System.DirectoryServices.Protocols;
using System.Net;
using System.Security.Cryptography.X509Certificates;
using CommonLibraries.Accounts.Settings;

namespace CommonLibraries.Accounts.Services.Login.Directory;

/// <summary>
/// One connection to the directory, encrypted as the settings say. For one thread, and for a short time. It has to sign in
/// before it searches. Everything that goes wrong is a <see cref="DirectoryFailureException"/>.
/// </summary>
internal sealed class DirectoryConnection : IDisposable
{
    private const int LdapsPort = 636;
    private const int LdapPort = 389;

    // The first is from RFC 4511. The libraries make the others themselves, for a filter that is none and a server that is not there.
    private const int InvalidCredentials = 49;
    private const int FilterError = 87;
    private const int ServerDown = 81;

    private static readonly Lock LibraryOptions = new();

    private readonly LdapConnection _connection;
    private readonly string _server;
    private readonly bool _isEncrypted;
    private readonly DirectoryInfo? _authorities;
    private bool _needsStartTls;
    private bool _certificateRefused;

    /// <param name="settings">Say where the server is.</param>
    /// <param name="certificates">Private authorities; null for those of the computer.</param>
    public DirectoryConnection(DirectoryLoginSettings settings, DirectoryCertificates? certificates)
    {
        var ldaps = settings.Encryption == DirectoryEncryption.Ldaps;
        _server = settings.Host!;
        _isEncrypted = settings.Encryption != DirectoryEncryption.None;
        var address = new LdapDirectoryIdentifier(_server, settings.Port ?? (ldaps ? LdapsPort : LdapPort), fullyQualifiedDnsHostName: true,
            connectionless: false);
        // The libraries count whole seconds, and take 0 for no limit.
        var timeout = TimeSpan.FromSeconds(Math.Ceiling(settings.Timeout.TotalSeconds));
        _connection = create(address, timeout);
        try
        {
            _connection.Timeout = timeout;
            // Otherwise a query before a login would sign in by itself.
            _connection.AutoBind = false;
            var options = _connection.SessionOptions;
            options.ProtocolVersion = 3;
            options.ReferralChasing = ReferralChasingOptions.None;
            options.SecureSocketLayer = ldaps;
            if (_isEncrypted && certificates != null)
                _authorities = trust(certificates);
            _needsStartTls = settings.Encryption == DirectoryEncryption.StartTls;
            if (_needsStartTls)
                connect();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>
    /// Signs in. False when the directory answers with a refusal, whatever it is; <paramref name="reason"/> has its words. .NET
    /// drops the number of every refusal but the one for a wrong password.
    /// </summary>
    public bool TryBind(string name, string password, out string? reason)
    {
        // Many servers answer "welcome" to an empty password and mean a visitor without a name. The libraries end a password at
        // the character 0, so one that starts with it is empty too.
        ArgumentException.ThrowIfNullOrEmpty(password);
        if (password.Contains('\0'))
            throw new ArgumentException("A password cannot have the character 0.", nameof(password));
        reason = null;
        try
        {
            return WindowsLdapLock.Alone(() =>
            {
                if (_needsStartTls)
                    startTls();
                _connection.Bind(new NetworkCredential(name, password));
                return true;
            });
        }
        catch (DirectoryException ex) when (ex is DirectoryOperationException or LdapException { ErrorCode: InvalidCredentials })
        {
            reason = wordsOf(ex);
            return false;
        }
        catch (DirectoryException ex)
        {
            throw problem(ex);
        }
    }

    /// <summary>The entries that match; none when the base does not exist. Results on other servers are left out.</summary>
    /// <param name="searchBase">Where to look.</param>
    /// <param name="scope">The entry itself, or everything below it too.</param>
    /// <param name="filter">What has to match.</param>
    /// <param name="most">More entries than this are not read.</param>
    /// <param name="attributes">What to read.</param>
    public IReadOnlyList<SearchResultEntry> Search(string searchBase, SearchScope scope, string filter, int most, params string[] attributes)
    {
        if (_needsStartTls)
            throw new InvalidOperationException("The connection is not encrypted before it has signed in.");
        var request = new SearchRequest(searchBase, filter, scope, attributes) { SizeLimit = most, TimeLimit = _connection.Timeout };
        try
        {
            return entriesOf(send(request));
        }
        catch (DirectoryOperationException ex) when (codeOf(ex) == (int)ResultCode.SizeLimitExceeded)
        {
            return entriesOf(ex.Response);
        }
        catch (DirectoryOperationException ex) when (codeOf(ex) is (int)ResultCode.NoSuchObject or (int)ResultCode.InvalidDNSyntax)
        {
            return [];
        }
        catch (DirectoryException ex)
        {
            throw problem(ex);
        }
    }

    public void Dispose()
    {
        _connection.Dispose();
        try
        {
            _authorities?.Delete(recursive: true);
        }
        catch (IOException)
        {
            // It holds public certificates only, in the folder for temporary files.
        }
    }

    private static LdapConnection create(LdapDirectoryIdentifier address, TimeSpan timeout)
    {
        if (OperatingSystem.IsWindows())
            return new LdapConnection(address, null, AuthType.Basic);
        lock (LibraryOptions)
        {
            OpenLdapLibrary.SetOptions(timeout);
            return new LdapConnection(address, null, AuthType.Basic);
        }
    }

    private DirectoryInfo? trust(DirectoryCertificates certificates)
    {
        var options = _connection.SessionOptions;
        if (OperatingSystem.IsWindows())
        {
            options.VerifyServerCertificate = (_, certificate) =>
            {
                using var received = new X509Certificate2(certificate);
                _certificateRefused = !certificates.Accept(received, _server);
                return !_certificateRefused;
            };
            return null;
        }
        var folder = certificates.WriteFolder();
        options.TrustedCertificatesDirectory = folder.FullName;
        options.StartNewTlsSessionContext();
        return folder;
    }

    private void startTls()
    {
        try
        {
            _connection.SessionOptions.StartTransportLayerSecurity(null);
            _needsStartTls = false;
        }
        catch (DirectoryException ex)
        {
            throw problem(ex);
        }
    }

    /// <summary>
    /// Asks with a filter that is none. .NET connects with the timeout, and on Linux tells libldap the address of the server, only
    /// for a query or a login, and the library refuses this query before it sends anything. A real one would be a risk: OpenLDAP
    /// can still be busy with it when StartTLS arrives, and refuses that then.
    /// </summary>
    private void connect()
    {
        try
        {
            send(new SearchRequest("", "(", SearchScope.Base));
        }
        catch (LdapException ex) when (ex.ErrorCode == FilterError)
        {
            // As expected: connected.
        }
        catch (DirectoryException ex)
        {
            throw problem(ex);
        }
    }

    private DirectoryResponse send(SearchRequest request) => WindowsLdapLock.Together(() => _connection.SendRequest(request));

    private DirectoryFailureException problem(DirectoryException ex)
    {
        if (_certificateRefused)
            return new DirectoryFailureException($"The certificate of the directory {_server} is not accepted: it has expired, is for another " +
                "name than LoginSettings:Directory:Host, or is not from an authority in LoginSettings:Directory:CaCertificatesPath.", inner: ex);
        if (ex is LdapException { ErrorCode: FilterError })
            return new DirectoryFailureException("The directory does not understand LoginSettings:Directory:Names.", settingsAreWrong: true, ex);
        // Linux does not tell that a certificate was the reason, and Windows only when the private authorities are ours to check.
        var hint = _isEncrypted && ex is LdapException { ErrorCode: ServerDown }
            ? " If the server can be reached, check its certificate: it has to be for the name in LoginSettings:Directory:Host, and from an " +
              "authority that this computer trusts or that is in LoginSettings:Directory:CaCertificatesPath."
            : "";
        return new DirectoryFailureException($"The directory {_server} does not answer as it should: {wordsOf(ex)}{hint}", inner: ex);
    }

    private static string wordsOf(DirectoryException ex) =>
        ex is LdapException { ServerErrorMessage: { } words } ? $"{ex.Message} {words.Trim('\0', '\r', '\n', ' ')}" : ex.Message;

    private static SearchResultEntry[] entriesOf(DirectoryResponse? response) =>
        response is SearchResponse found ? [.. found.Entries.Cast<SearchResultEntry>()] : [];

    private static int? codeOf(DirectoryOperationException ex) => (int?)ex.Response?.ResultCode;
}
