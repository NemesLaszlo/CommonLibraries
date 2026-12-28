using CommonLibraries.Accounts.Services.Login.Local;

namespace CommonLibraries.Accounts.Services.Accounts;

/// <summary>
/// The email addresses of accounts. Several accounts can have the same address until one of them proves it; from then on it is
/// reserved for this one.
/// </summary>
internal interface IAccountEmailService
{
    /// <summary>Confirms the address that the token was sent to, when it is still that of the account.</summary>
    /// <exception cref="AppException">The link does not work any more, or another account has confirmed the address.</exception>
    Task ConfirmAsync(string token, CancellationToken cancelToken);

    /// <summary>
    /// Gives the account of somebody who has entered its password another address, which is not confirmed. Links that were sent to the old
    /// one end.
    /// </summary>
    /// <param name="accountId">The account.</param>
    /// <param name="verifiedHash">What <see cref="IPasswordCheckService.CheckOwnAsync"/> returned for the password.</param>
    /// <param name="email">The new address.</param>
    /// <param name="cancelToken">Cancels the work.</param>
    /// <returns>False when it is the same address, perhaps with other capital letters. Then it stays as confirmed as it was.</returns>
    /// <exception cref="AppException">Those of <see cref="IPasswordCheckService.LockAsync"/>.</exception>
    Task<bool> ChangeOwnAsync(Guid accountId, string verifiedHash, string email, CancellationToken cancelToken);

    /// <summary>
    /// Stores the address that the company says somebody has, and reserves it. Accounts that only claimed it lose it. Nothing is written
    /// when nothing has changed.
    /// </summary>
    /// <param name="accountId">An account of the directory. When it has just been deleted, nothing happens.</param>
    /// <param name="email">The address, or null when the person has none: then the account has none either.</param>
    /// <param name="cancelToken">Cancels the work.</param>
    /// <returns>The other account that has confirmed the address, so that this one has none now; otherwise null.</returns>
    Task<Guid?> SetProvenAsync(Guid accountId, string? email, CancellationToken cancelToken);

    /// <summary>True when another account has confirmed the address.</summary>
    Task<bool> IsTakenAsync(string emailKey, Guid accountId, CancellationToken cancelToken);

    /// <summary>
    /// The other accounts that have the address and did not confirm it; none for null. Ask before the transaction begins, and lock them in
    /// it with <see cref="AccountLock.LockAccountsAsync"/>.
    /// </summary>
    Task<IReadOnlyList<Guid>> FindClaimsAsync(string? emailKey, Guid accountId, CancellationToken cancelToken);

    /// <summary>
    /// Reserves an address for the account that has proved it, in the transaction of the caller, who has locked it together with the claims.
    /// These lose the address. False when it is not the address of the account any more.
    /// </summary>
    Task<bool> ReserveAsync(Guid accountId, string emailKey, IReadOnlyList<Guid> claims, CancellationToken cancelToken);
}
