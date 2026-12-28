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
}
