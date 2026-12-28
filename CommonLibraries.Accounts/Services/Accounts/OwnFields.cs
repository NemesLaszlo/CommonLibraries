namespace CommonLibraries.Accounts.Services.Accounts;

internal sealed class OwnFields<TFields>(IAccountProfile<TFields> profile) : IOwnFields where TFields : class
{
    public Task<bool> AreCompleteAsync(Guid accountId, CancellationToken cancelToken) => profile.IsCompleteAsync(accountId, cancelToken);
}
