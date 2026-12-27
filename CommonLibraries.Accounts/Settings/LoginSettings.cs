namespace CommonLibraries.Accounts.Settings;

/// <summary>
/// The section <c>LoginSettings</c>. Everything has a default: without the section, users have local accounts. The file
/// <c>docs/login-settings.jsonc</c> has the section with all defaults, ready to copy. Changes need a restart, except that of
/// <see cref="LocalLoginSettings.AllowRegistration"/>.
/// </summary>
internal class LoginSettings
{
    /// <summary>The name of the section.</summary>
    public const string Section = "LoginSettings";

    /// <summary>Accounts of the application itself, with a password.</summary>
    public LocalLoginSettings Local { get; set; } = new();

    /// <summary>The LDAP server or Active Directory, and the login with a name and password from there.</summary>
    public DirectoryLoginSettings Directory { get; set; } = new();

    /// <summary>The login with the Windows account of the computer.</summary>
    public WindowsLoginSettings Windows { get; set; } = new();

    /// <summary>The login at Microsoft, Google or Okta.</summary>
    public OAuthLoginSettings OAuthSettings { get; set; } = new();

    /// <summary>
    /// How long somebody stays signed in without using the application; 14 days by default, longer than zero. Each use starts the
    /// time again. Sessions from a provider have <see cref="OAuthLoginSettings.SessionDuration"/> instead. Example:
    /// <c>60.12:00:00</c> is 60 days and 12 hours.
    /// </summary>
    public TimeSpan SessionDuration { get; set; } = TimeSpan.FromDays(14);

    /// <summary>
    /// How long a server may take to notice that a session was ended on another server; 30 seconds by default, at least a
    /// second and at most a day. A shorter time asks the database more often.
    /// </summary>
    public TimeSpan SessionCheckInterval { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>How many attempts are accepted.</summary>
    public LimitSettings Limits { get; set; } = new();

    /// <summary>How often the directory is asked again about somebody who is signed in; 15 minutes.</summary>
    public TimeSpan DirectoryRecheckInterval { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>How long sessions go on while the directory does not answer; 8 hours.</summary>
    public TimeSpan DirectoryOfflineLimit { get; set; } = TimeSpan.FromHours(8);

    /// <summary>The certificate that encrypts the keys in the database; none by default.</summary>
    public KeyCertificateSettings KeyCertificate { get; set; } = new();

    /// <summary>The names of the login methods that are switched on.</summary>
    internal IEnumerable<string> EnabledMethods =>
        new[] { (Name: "local", Local.Enabled), (Name: "directory", Directory.Enabled), (Name: "windows", Windows.Enabled) }
            .Where(m => m.Enabled).Select(m => m.Name).Concat(OAuthSettings.EnabledProviders.Select(p => p.Name));
}

/// <summary>Accounts of the application itself.</summary>
internal class LocalLoginSettings
{
    /// <summary>The name of the section, which is also bound on its own for what changes while the application runs.</summary>
    public const string Section = LoginSettings.Section + ":Local";

    /// <summary>True (default) to let people sign in with a user name and password of the application.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>True (default) when visitors can make an account. When false, only administrators make accounts. A change takes
    /// effect while the application runs.</summary>
    public bool AllowRegistration { get; set; } = true;

    /// <summary>
    /// True when an account works only after its email address was confirmed; false by default. The application has to send emails.
    /// </summary>
    public bool RequireConfirmedEmail { get; set; }
}

/// <summary>The login with the Windows account of the computer. The users come from the Active Directory in <c>Directory</c>.</summary>
internal class WindowsLoginSettings
{
    /// <summary>True to accept this login; false by default.</summary>
    public bool Enabled { get; set; }

    /// <summary>The DNS name of the domain, such as <c>corp.example.com</c>; needed when this login is on. Users of other domains are refused.</summary>
    public string? Domain { get; set; }

    /// <summary>
    /// Says that the reverse proxy gives each user a connection of their own to the application. Otherwise one user would get
    /// the login of another, so this login is refused behind a proxy. False by default.
    /// </summary>
    public bool ProxyKeepsConnections { get; set; }
}

/// <summary>
/// How many attempts are accepted within <see cref="Window"/>. Each number is at least 1. A client is an address, for IPv6 its
/// /48 network.
/// </summary>
internal class LimitSettings
{
    /// <summary>The time in which attempts are counted, and so the longest wait; 15 minutes by default, longer than zero.</summary>
    public TimeSpan Window { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>Wrong passwords for one local name from one client; 5.</summary>
    public int LocalMaxFailures { get; set; } = 5;

    /// <summary>Wrong passwords for one name of the directory from one client; 3.</summary>
    public int DirectoryMaxFailures { get; set; } = 3;

    /// <summary>
    /// Wrong passwords for one name of the directory from all clients together; 4. Keep it below the limit of the directory,
    /// which would lock the user everywhere.
    /// </summary>
    public int DirectoryMaxFailuresFromAllClients { get; set; } = 4;

    /// <summary>Wrong passwords from one client for all names together; 100.</summary>
    public int MaxFailuresPerClient { get; set; } = 100;

    /// <summary>Registrations, password resets and confirmations from one client; 20.</summary>
    public int MaxRequestsPerClient { get; set; } = 20;
}

/// <summary>The certificate that encrypts the keys in the database.</summary>
internal class KeyCertificateSettings
{
    /// <summary>
    /// The file, in the format PKCS #12 (<c>.pfx</c>). It needs an RSA key.
    /// Empty by default: the keys are stored as they are.
    /// </summary>
    public string? Path { get; set; }

    /// <summary>The password of the file; empty by default.</summary>
    public string? Password { get; set; }
}
