namespace CommonLibraries.Accounts.Services.Login.OAuth;

/// <summary>The logins at providers with which somebody can sign in to an account.</summary>
internal interface ILinkedLoginService
{
    /// <summary>The names of the providers, in the order of the alphabet.</summary>
    Task<string[]> ReadAsync(Guid accountId, CancellationToken cancelToken);

    /// <summary>Removes a login. The last way to sign in stays.</summary>
    /// <exception cref="AppException">
    /// <see cref="AccountError.NotFound"/>: it is not linked. <see cref="AccountError.NotAllowed"/>: nobody could sign in to the account
    /// any more.
    /// </exception>
    Task RemoveAsync(Guid accountId, string provider, CancellationToken cancelToken);
}
