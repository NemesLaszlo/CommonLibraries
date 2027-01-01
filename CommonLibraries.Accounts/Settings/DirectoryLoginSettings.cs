using CommonLibraries.Accounts.Authorization;

namespace CommonLibraries.Accounts.Settings;

/// <summary>The LDAP server or Active Directory that people sign in with.</summary>
internal class DirectoryLoginSettings
{
    /// <summary>True to accept the login with a name and password of the directory; false by default.</summary>
    public bool Enabled { get; set; }

    /// <summary>The kind of directory: <c>ActiveDirectory</c>, the default, or <c>OpenLdap</c>.</summary>
    public DirectoryType Type { get; set; }

    /// <summary>
    /// The name of the server, such as <c>dc1.example.com</c>. Needed, and it has to be a name in the server's certificate.
    /// On Linux, <c>localhost</c> does not work with encryption: the certificate is compared with the name of the computer then.
    /// </summary>
    public string? Host { get; set; }

    /// <summary>
    /// The port, 1 to 65535. By default 636 with <see cref="DirectoryEncryption.Ldaps"/>, and 389 otherwise.
    /// </summary>
    public int? Port { get; set; }

    /// <summary>How the connection is protected: <c>Ldaps</c>, the default, <c>StartTls</c> or <c>None</c>.</summary>
    public DirectoryEncryption Encryption { get; set; }

    /// <summary>
    /// A file, or a folder with files, that has the certificates of a private authority in the PEM format, such as
    /// <c>/etc/app/company-ca.pem</c>. By default the authorities that the computer trusts count.
    /// </summary>
    public string? CaCertificatesPath { get; set; }

    /// <summary>
    /// The distinguished name of the entry below which the users are, such as <c>OU=Staff,DC=example,DC=com</c>. Needed. Whoever
    /// is somewhere else in the directory cannot sign in.
    /// </summary>
    public string? LdapRoot { get; set; }

    /// <summary>
    /// The service account that looks users up. Needed; it has to read only. A distinguished name such as
    /// <c>CN=reader,DC=example,DC=com</c>, and in Active Directory also <c>EXAMPLE\reader</c> or <c>reader@example.com</c>.
    /// </summary>
    public string? User { get; set; }

    /// <summary>The password of the service account. Needed.</summary>
    public string? Password { get; set; }

    /// <summary>
    /// How long a login waits for the directory, and each connection and query in it; 10 seconds. Parts of a second count as a
    /// whole one for connections and queries.
    /// </summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The login names of people who are always administrators, such as <c>ada</c>; nobody by default. A name that nobody or several
    /// people have in the directory gives nothing, and the log warns; the start stops when nobody could become an administrator then.
    /// Remove the name of somebody who leaves: whoever gets it in the directory would be an administrator.
    /// </summary>
    public string[]? AdminUsers { get; set; }

    /// <summary>
    /// For each permission of the application, the groups whose members get it; none by default. A group is a distinguished name such as
    /// <c>CN=Admins,OU=Groups,DC=example,DC=com</c>, and in Active Directory also <c>EXAMPLE\Admins</c>. In Active Directory,
    /// members of groups in these groups get it too. A group that the directory does not have stops the start.
    /// </summary>
    public Dictionary<string, string[]> PermissionGroups { get; set; } = [];

    /// <summary>
    /// How often the directory is asked again about somebody who is signed in; 15 minutes. So long can somebody who was disabled
    /// there go on working.
    /// </summary>
    public TimeSpan RecheckInterval { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>
    /// How long sessions go on while the directory does not answer; 8 hours. Not shorter than <see cref="RecheckInterval"/>.
    /// </summary>
    public TimeSpan OfflineLimit { get; set; } = TimeSpan.FromHours(8);

    /// <summary>The names in the directory, where they differ from what is usual for <see cref="Type"/>.</summary>
    public DirectoryNameSettings Names { get; set; } = new();

    /// <summary><see cref="AdminUsers"/> without empty names.</summary>
    internal IEnumerable<string> FilledAdminUsers => filled(AdminUsers);

    /// <summary>
    /// The groups of <see cref="PermissionGroups"/> for a permission, without empty names. Upper and lower case do not matter:
    /// environment variables are often written in upper case.
    /// </summary>
    internal IEnumerable<string> GroupsOf(string permission) =>
        PermissionGroups.Where(p => p.Key.Equals(permission, StringComparison.OrdinalIgnoreCase)).SelectMany(p => filled(p.Value));

    /// <summary>
    /// True when the settings say which people of the directory are administrators. Then nobody else becomes the first one by coming first.
    /// </summary>
    internal bool NamesAdministrators => Enabled && (FilledAdminUsers.Any() || GroupsOf(AppPermissions.SuperAdmin).Any());

    private static IEnumerable<string> filled(string[]? names) =>
        (names ?? []).Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim());
}
