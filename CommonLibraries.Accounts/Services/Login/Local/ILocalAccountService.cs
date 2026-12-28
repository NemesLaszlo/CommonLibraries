namespace CommonLibraries.Accounts.Services.Login.Local;

/// <summary>Creates accounts with a password and lets them in. Each method returns the account that may sign in.</summary>
internal interface ILocalAccountService
{
    /// <summary>Creates the first administrator, which works once.</summary>
    Task<Guid> SetUpAsync(string userName, string? email, string password, CancellationToken cancelToken);

    /// <summary>Creates the account of a visitor.</summary>
    /// <param name="userName">The user name.</param>
    /// <param name="email">The email address, which nobody has confirmed yet.</param>
    /// <param name="password">The password.</param>
    /// <param name="saveFields">Saves the application's own fields, in the transaction of the account; null when there are none.</param>
    /// <param name="client">The client, from <see cref="ClientAddress"/>.</param>
    /// <param name="cancelToken">Cancels the work.</param>
    Task<Guid> RegisterAsync(string userName, string email, string password, Func<Guid, Task>? saveFields, string? client,
        CancellationToken cancelToken);

    /// <summary>
    /// Checks a name and a password, and whether the account may sign in. Only somebody with the right password is told why not.
    /// </summary>
    Task<Guid> SignInAsync(string userName, string password, string? client, CancellationToken cancelToken);
}
