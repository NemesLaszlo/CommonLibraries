namespace CommonLibraries.Accounts.Settings;

/// <summary>
/// The section <c>LoginSettings</c>. Everything has a default: without the section, users have local accounts. The file
/// <c>appsettings.sample.json</c> of this project has the section with all defaults, ready to copy. Changes need a restart, except that of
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

    /// <summary>The certificate that encrypts the keys in the database; none by default.</summary>
    public KeyCertificateSettings KeyCertificate { get; set; } = new();

    /// <summary>The names of the login methods that are switched on.</summary>
    internal IEnumerable<string> EnabledMethods =>
        new[] { (Name: "local", Local.Enabled), (Name: "directory", Directory.Enabled), (Name: "windows", Windows.Enabled) }
            .Where(m => m.Enabled).Select(m => m.Name).Concat(OAuthSettings.EnabledProviders.Select(p => p.Name));
}
