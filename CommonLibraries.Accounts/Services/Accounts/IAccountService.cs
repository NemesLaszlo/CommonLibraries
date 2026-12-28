namespace CommonLibraries.Accounts.Services.Accounts;

/// <summary>Accounts, for the code of the application.</summary>
public interface IAccountService
{
    /// <summary>
    /// Ends all sessions of an account. Other servers and open connections notice within <c>LoginSettings:SessionCheckInterval</c>, 30
    /// seconds by default. A command is such another server: what it ends can be used on a running one for that time. The same goes for
    /// code without a request, such as a job, when it calls this in a transaction of its own.
    /// </summary>
    Task EndAllSessionsAsync(Guid accountId, CancellationToken cancelToken = default);
}
