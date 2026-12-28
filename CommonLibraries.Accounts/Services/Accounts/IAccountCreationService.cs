namespace CommonLibraries.Accounts.Services.Accounts;

/// <summary>Creates accounts, for every way to get one.</summary>
internal interface IAccountCreationService
{
    /// <summary>True once the first administrator was created. It never becomes false again.</summary>
    Task<bool> IsSetupDoneAsync(CancellationToken cancelToken);

    /// <summary>Creates an account in a transaction of its own. In the event, the person is their own actor.</summary>
    /// <param name="account">The account.</param>
    /// <param name="first">Whether it becomes the first administrator.</param>
    /// <param name="saveMore">
    /// Saves what belongs to the account, in the same transaction. It can run again, after nothing of the first time was kept.
    /// </param>
    /// <param name="cancelToken">Cancels the work.</param>
    /// <returns>The id of the account.</returns>
    /// <exception cref="AppException">The user name is taken, or somebody else has become the first administrator.</exception>
    Task<Guid> CreateAsync(NewAccount account, FirstAdministrator first, Func<Guid, Task>? saveMore, CancellationToken cancelToken);
}
