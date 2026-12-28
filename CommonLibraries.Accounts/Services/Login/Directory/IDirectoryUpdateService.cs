namespace CommonLibraries.Accounts.Services.Login.Directory;

/// <summary>Brings an account up to date with what the directory has just said about the person.</summary>
internal interface IDirectoryUpdateService
{
    /// <summary>
    /// Takes over the permissions and the email address, and remembers that the directory has answered. The address counts as confirmed,
    /// because the company administers it. When another account has confirmed it, this one has none until that one gives it up, and the
    /// log says so once. An address that cannot be used is ignored: the account keeps the one that it has.
    /// </summary>
    Task UpdateAsync(Guid accountId, DirectoryUser user, CancellationToken cancelToken);

    /// <summary>
    /// Takes the address away from the account of somebody whom the directory does not have any more. The company may give it to somebody
    /// else, who would then get the emails, and could not have it here.
    /// </summary>
    Task RemoveAddressAsync(Guid accountId, CancellationToken cancelToken);
}
