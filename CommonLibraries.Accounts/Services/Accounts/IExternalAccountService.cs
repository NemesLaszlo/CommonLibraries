using CommonLibraries.Accounts.Models.Accounts;

namespace CommonLibraries.Accounts.Services.Accounts;

/// <summary>The accounts of people whom the directory or a provider knows.</summary>
internal interface IExternalAccountService
{
    /// <summary>The account that this person signs in to, or null.</summary>
    Task<Account?> FindAsync(ExternalIdentity identity, CancellationToken cancelToken);

    /// <summary>
    /// Creates an account for this person, with a free user name. When another request does the same at this moment, there is one
    /// account, and both get it.
    /// </summary>
    /// <param name="identity">Who it is.</param>
    /// <param name="account">The account, with a name from <see cref="FreeUserName.Of"/>.</param>
    /// <param name="first">Whether it becomes the first administrator.</param>
    /// <param name="isEmailConfirmed">True when the address is proved, so no other account may have it.</param>
    /// <param name="cancelToken">Cancels the work.</param>
    /// <returns>The id of the account.</returns>
    /// <exception cref="AppException">
    /// Another account has confirmed the address, or somebody else has become the first administrator.
    /// </exception>
    Task<Guid> CreateAsync(ExternalIdentity identity, NewAccount account, FirstAdministrator first, bool isEmailConfirmed,
        CancellationToken cancelToken);
}
