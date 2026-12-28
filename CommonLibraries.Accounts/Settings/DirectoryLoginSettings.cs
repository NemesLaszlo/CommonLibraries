namespace CommonLibraries.Accounts.Settings;

/// <summary>The kinds of directory. They differ in the names of attributes, see <see cref="DirectoryNameSettings"/>.</summary>
internal enum DirectoryType
{
    /// <summary>Active Directory, or Samba as a domain controller.</summary>
    ActiveDirectory,

    /// <summary>OpenLDAP, or another server with its names.</summary>
    OpenLdap
}

/// <summary>How the connection to the directory is protected.</summary>
internal enum DirectoryEncryption
{
    /// <summary>Encrypted from the start (LDAPS). The right choice for most servers.</summary>
    Ldaps,

    /// <summary>
    /// Begins without encryption and switches it on before a name or password is sent, for servers that offer only this.
    /// </summary>
    StartTls,

    /// <summary>
    /// Not at all: everybody on the way can read the passwords. Only for tests; the log warns at every start.
    /// </summary>
    None
}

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
    /// The login names of people who are always administrators, such as <c>ada</c>; nobody by default. A name that the directory
    /// does not have stops the start.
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

    private static IEnumerable<string> filled(string[]? names) =>
        (names ?? []).Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim());
}

/// <summary>
/// What the directory calls things. Each is null by default, which means the usual name of the directory's type; the comments
/// have it for Active Directory first and for OpenLDAP second.
/// </summary>
internal class DirectoryNameSettings
{
    /// <summary>
    /// The filter that finds people only: <c>(&amp;(objectCategory=person)(objectClass=user))</c> or <c>(objectClass=person)</c>.
    /// </summary>
    public string? UserFilter { get; set; }

    /// <summary>The attribute with the login name: <c>sAMAccountName</c> or <c>uid</c>.</summary>
    public string? UserName { get; set; }

    /// <summary>
    /// The attribute with an id that never changes: <c>objectGUID</c> or <c>entryUUID</c>. Do not change this setting later:
    /// everybody would get a new account.
    /// </summary>
    public string? Id { get; set; }

    /// <summary>The attribute with the name to show: <c>displayName</c> or <c>cn</c>.</summary>
    public string? DisplayName { get; set; }

    /// <summary>The attribute with the email address: <c>mail</c> in both.</summary>
    public string? Email { get; set; }

    /// <summary>
    /// The attribute that tells who is disabled: <c>userAccountControl</c> or <c>pwdAccountLockedTime</c>. Another one, such as
    /// <c>nsAccountLock</c>, has to be <c>TRUE</c> for those who are. The service account has to be able to read it: in OpenLDAP a
    /// missing value means that the person is not disabled.
    /// </summary>
    public string? Disabled { get; set; }

    /// <summary>
    /// The attribute of a group with its members: for OpenLDAP <c>member</c>, <c>uniqueMember</c> and <c>memberUid</c> together.
    /// Active Directory does not use this setting.
    /// </summary>
    public string? GroupMember { get; set; }
}
