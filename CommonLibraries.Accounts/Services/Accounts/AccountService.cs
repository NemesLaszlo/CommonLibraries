using CommonLibraries.Accounts.Services.Sessions;

namespace CommonLibraries.Accounts.Services.Accounts;

internal sealed class AccountService(ISessionService sessions) : IAccountService
{
    public Task EndAllSessionsAsync(Guid accountId, CancellationToken cancelToken = default) => sessions.EndAllAsync(accountId, cancelToken);
}
