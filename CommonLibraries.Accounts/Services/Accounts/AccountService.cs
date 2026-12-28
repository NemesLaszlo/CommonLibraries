using CommonLibraries.Accounts.Services.Sessions;

namespace CommonLibraries.Accounts.Services.Accounts;

internal sealed class AccountService(ISessionService sessions, IAccountDeletionService deletion) : IAccountService
{
    public Task EndAllSessionsAsync(Guid accountId, CancellationToken cancelToken = default) => sessions.EndAllAsync(accountId, cancelToken);

    public Task DeleteAsync(Guid accountId, CancellationToken cancelToken = default) => deletion.DeleteAsync(accountId, null, null, cancelToken);
}
