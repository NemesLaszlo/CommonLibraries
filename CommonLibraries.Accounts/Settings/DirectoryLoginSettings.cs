namespace CommonLibraries.Accounts.Settings;

/// <summary>The kinds of directory.</summary>
public enum DirectoryType
{
    /// <summary>Active Directory, or Samba as a domain controller.</summary>
    ActiveDirectory,

    /// <summary>OpenLDAP, or another server with its names.</summary>
    OpenLdap
}

/// <summary>The LDAP server or Active Directory.</summary>
public class DirectoryLoginSettings
{
    /// <summary>True to accept the login with a name and password of the directory.</summary>
    public bool Enabled { get; set; }

    /// <summary>The kind of directory.</summary>
    public DirectoryType Type { get; set; }

    /// <summary>The name of the server, as its certificate has it.</summary>
    public string? Server { get; set; }

    /// <summary>The port; when null, 636, or 389 with StartTLS or without encryption.</summary>
    public int? Port { get; set; }

    /// <summary>True to begin without encryption and switch it on before anything is sent, instead of LDAPS.</summary>
    public bool StartTls { get; set; }

    /// <summary>True to send passwords through the network as they are. Only for tests.</summary>
    public bool AllowUnencrypted { get; set; }

    /// <summary>The file or folder with the certificates of a private authority (PEM).</summary>
    public string? CaCertificatesPath { get; set; }

    /// <summary>Where the users are, such as <c>OU=Staff,DC=example,DC=com</c>.</summary>
    public string? SearchBase { get; set; }

    /// <summary>The service account that looks users up.</summary>
    public string? UserName { get; set; }

    /// <summary>The password of the service account.</summary>
    public string? Password { get; set; }

    /// <summary>How long a connection or a query may take; 10 seconds.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>The names in the directory of people who are always administrators.</summary>
    public string[]? AdminUsers { get; set; }

    /// <summary>For each role, the groups of the directory whose members get it.</summary>
    public Dictionary<string, string[]> RoleGroups { get; set; } = [];
}
