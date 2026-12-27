namespace CommonLibraries.Accounts.Settings;

/// <summary>The section <c>LoginSettings</c>. Everything has a default: without the section, users have local accounts.</summary>
public class LoginSettings
{
    /// <summary>The name of the section.</summary>
    public const string Section = "LoginSettings";

    /// <summary>Accounts of the application itself, with a password.</summary>
    public LocalLoginSettings Local { get; set; } = new();

    /// <summary>The LDAP server or Active Directory, and the login with a name and password from there.</summary>
    public DirectoryLoginSettings Directory { get; set; } = new();

    /// <summary>The login with the Windows account of the computer.</summary>
    public WindowsLoginSettings Windows { get; set; } = new();

    /// <summary>The login at a provider.</summary>
    public OAuthLoginSettings OAuth { get; set; } = new();

    /// <summary>How long somebody stays signed in; 14 days. Sessions from a provider have their own limit.</summary>
    public TimeSpan SessionDuration { get; set; } = TimeSpan.FromDays(14);

    /// <summary>How long a server may take to notice that a session was ended elsewhere; 30 seconds.</summary>
    public TimeSpan SessionCheckInterval { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>The session cookie.</summary>
    public CookieSettings Cookie { get; set; } = new();

    /// <summary>
    /// The address under which browsers reach the application, such as <c>https://app.example.com</c>. Without it, the address of
    /// each request is used. Emails need it, because a caller can forge the address of a request.
    /// </summary>
    public string? PublicUrl { get; set; }

    /// <summary>
    /// The reverse proxies, as addresses or ranges such as <c>10.0.0.0/8</c>. The headers <c>X-Forwarded-For</c>,
    /// <c>X-Forwarded-Proto</c> and <c>X-Forwarded-Host</c> count from these only; without any, from nobody.
    /// </summary>
    public string[]? TrustedProxies { get; set; }

    /// <summary>The paths of SignalR hubs and event streams; <c>/hubs</c> when null.</summary>
    public string[]? HubPaths { get; set; }

    /// <summary>How many attempts are accepted.</summary>
    public LimitSettings Limits { get; set; } = new();

    /// <summary>How often the directory is asked again about somebody who is signed in; 15 minutes.</summary>
    public TimeSpan DirectoryRecheckInterval { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>How long sessions go on while the directory does not answer; 8 hours.</summary>
    public TimeSpan DirectoryOfflineLimit { get; set; } = TimeSpan.FromHours(8);

    /// <summary>The certificate that encrypts the keys in the database.</summary>
    public KeyCertificateSettings KeyCertificate { get; set; } = new();
}

/// <summary>Accounts of the application itself.</summary>
public class LocalLoginSettings
{
    /// <summary>True to accept these accounts.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>True when visitors can make an account.</summary>
    public bool AllowRegistration { get; set; } = true;

    /// <summary>True when an account works only after its email address was confirmed. The application has to send emails.</summary>
    public bool RequireConfirmedEmail { get; set; }
}

/// <summary>The login with the Windows account of the computer. The users come from the Active Directory in <c>Directory</c>.</summary>
public class WindowsLoginSettings
{
    /// <summary>True to accept this login.</summary>
    public bool Enabled { get; set; }

    /// <summary>The DNS name of the domain, such as <c>corp.example.com</c>. Users of other domains are refused.</summary>
    public string? Domain { get; set; }

    /// <summary>
    /// Says that the reverse proxy gives each user a connection of their own to the application. Otherwise one user would get
    /// the login of another, so this login is refused behind a proxy.
    /// </summary>
    public bool ProxyKeepsConnections { get; set; }
}

/// <summary>The session cookie.</summary>
public class CookieSettings
{
    /// <summary>The name. On HTTPS it gets the prefix <c>__Host-</c>.</summary>
    public string Name { get; set; } = "session";
}

/// <summary>
/// How many attempts are accepted within <see cref="Window"/>. A client is an address, for IPv6 its /48 network.
/// </summary>
public class LimitSettings
{
    /// <summary>The time in which attempts are counted; 15 minutes.</summary>
    public TimeSpan Window { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>Wrong passwords for one local name from one client; 5.</summary>
    public int MaxFailures { get; set; } = 5;

    /// <summary>Wrong passwords for one name of the directory from one client; 3.</summary>
    public int DirectoryMaxFailures { get; set; } = 3;

    /// <summary>
    /// Wrong passwords for one name of the directory from all clients together; 4. Keep it below the limit of the directory,
    /// which would lock the user everywhere.
    /// </summary>
    public int DirectoryMaxFailuresPerName { get; set; } = 4;

    /// <summary>Wrong passwords from one client for all names together; 100.</summary>
    public int MaxFailuresPerClient { get; set; } = 100;

    /// <summary>Registrations, password resets and confirmations from one client; 20.</summary>
    public int MaxRequestsPerClient { get; set; } = 20;
}

/// <summary>The certificate that encrypts the keys in the database.</summary>
public class KeyCertificateSettings
{
    /// <summary>The file, in the format PKCS #12 (<c>.pfx</c>). Without it, the keys are stored as they are.</summary>
    public string? Path { get; set; }

    /// <summary>The password of the file.</summary>
    public string? Password { get; set; }
}
