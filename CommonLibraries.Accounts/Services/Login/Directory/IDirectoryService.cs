namespace CommonLibraries.Accounts.Services.Login.Directory;

/// <summary>The people in the LDAP server or Active Directory of <c>LoginSettings:Directory</c>.</summary>
internal interface IDirectoryService
{
    /// <summary>
    /// Checks a name and password. Never throws because of the directory: <see cref="DirectoryAnswer.NoAnswer"/> says that it
    /// could not be asked, and the log tells why.
    /// </summary>
    Task<DirectoryResult> SignInAsync(string userName, string password, CancellationToken cancelToken = default);

    /// <summary>
    /// Looks somebody up again by <see cref="DirectoryUser.Id"/>, also after a change of the name. Never
    /// <see cref="DirectoryAnswer.WrongPassword"/>.
    /// </summary>
    Task<DirectoryResult> FindAsync(string id, CancellationToken cancelToken = default);

    /// <summary>
    /// Looks somebody up by the security identifier of their Windows account, which no other account ever has. Whoever is not in the domain
    /// of <c>LoginSettings:Windows</c> is not found. Never <see cref="DirectoryAnswer.WrongPassword"/>.
    /// </summary>
    Task<DirectoryResult> FindBySidAsync(string sid, CancellationToken cancelToken = default);

    /// <summary>
    /// The same by the name in a Kerberos ticket, such as <c>ada@CORP.EXAMPLE.COM</c>. When it can mean more than one entry of the domain,
    /// nobody is found.
    /// </summary>
    Task<DirectoryResult> FindByPrincipalAsync(string principal, CancellationToken cancelToken = default);
}
