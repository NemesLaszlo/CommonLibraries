namespace CommonLibraries.Accounts.Services.Accounts;

/// <summary>Accounts, for the code of the application.</summary>
public interface IAccountService
{
    /// <summary>
    /// Ends all sessions of an account. Other servers and open connections notice within <c>LoginSettings:SessionCheckInterval</c>.
    /// </summary>
    Task EndAllSessionsAsync(Guid accountId, CancellationToken cancelToken = default);
}
