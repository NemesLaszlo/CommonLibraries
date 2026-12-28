namespace CommonLibraries.Accounts.Models.Accounts;

/// <summary>Where a user comes from. The numbers are stored.</summary>
public enum AccountSource
{
    /// <summary>Registered in the application.</summary>
    Local = 0,

    /// <summary>From the LDAP server or Active Directory.</summary>
    Directory = 1,

    /// <summary>From a provider such as Google.</summary>
    OAuth = 2
}
