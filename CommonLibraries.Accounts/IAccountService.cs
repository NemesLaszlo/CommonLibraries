using CommonLibraries.Accounts.Sessions;

namespace CommonLibraries.Accounts;

/// <summary>Accounts, for the code of the application.</summary>
public interface IAccountService
{
    /// <summary>
    /// Ends one session of an account. Other servers and open connections notice within <c>LoginSettings:SessionCheckInterval</c>.
    /// </summary>
    /// <returns>False when the account has no such session.</returns>
    Task<bool> EndSessionAsync(Guid accountId, Guid sessionId, CancellationToken cancelToken = default);

    /// <summary>
    /// Ends all sessions of an account. Other servers and open connections notice within <c>LoginSettings:SessionCheckInterval</c>.
    /// </summary>
    Task EndSessionsAsync(Guid accountId, CancellationToken cancelToken = default);
}

internal sealed class AccountService(AccountSessions sessions) : IAccountService
{
    public Task<bool> EndSessionAsync(Guid accountId, Guid sessionId, CancellationToken cancelToken = default) =>
        sessions.EndAsync(accountId, sessionId, cancelToken);

    public Task EndSessionsAsync(Guid accountId, CancellationToken cancelToken = default) => sessions.EndAllAsync(accountId, cancelToken);
}
