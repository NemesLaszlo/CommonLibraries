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

    /// <summary>Gives an account another address, which is not confirmed. Links that were sent to the old one end.</summary>
    /// <returns>False when it is the same address, perhaps with other capital letters. Then it stays as confirmed as it was.</returns>
    Task<bool> ChangeAsync(Guid accountId, string email, CancellationToken cancelToken);

    /// <summary>True when another account has confirmed the address.</summary>
    Task<bool> IsTakenAsync(string emailKey, Guid accountId, CancellationToken cancelToken);

    /// <summary>
    /// Reserves an address for the account that has proved it, in the transaction of the caller. Accounts that only claimed it lose
    /// it. False when it is not the address of the account any more.
    /// </summary>
    Task<bool> ReserveAsync(Guid accountId, string emailKey, CancellationToken cancelToken);
}
