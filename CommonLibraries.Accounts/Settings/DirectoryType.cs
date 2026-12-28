namespace CommonLibraries.Accounts.Settings;

/// <summary>The kinds of directory. They differ in the names of attributes, see <see cref="DirectoryNameSettings"/>.</summary>
internal enum DirectoryType
{
    /// <summary>Active Directory, or Samba as a domain controller.</summary>
    ActiveDirectory,

    /// <summary>OpenLDAP, or another server with its names.</summary>
    OpenLdap
}
