using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Models.Login;
using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Services.Login.Directory;
using CommonLibraries.Accounts.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Services.Login.OAuth;

internal sealed class LinkedLoginService(IAccountsDbContext db, IAccountEventService events, DirectoryStatus directory,
    IOptions<LoginSettings> login, IAccountErrors errors) : ILinkedLoginService
{
    public Task<string[]> ReadAsync(Guid accountId, CancellationToken cancelToken) =>
        ofAccount(accountId).Select(l => l.Provider).OrderBy(p => p).ToArrayAsync(cancelToken);

    public async Task RemoveAsync(Guid accountId, string provider, CancellationToken cancelToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancelToken);
        // Otherwise two requests could each remove one of the last two logins.
        var account = await db.LockAccountAsync(accountId, cancelToken)
            ?? throw errors.Create(AccountError.NotSignedIn, "Sign in first");
        var linked = await ReadAsync(accountId, cancelToken);
        if (!linked.Contains(provider))
            throw errors.Create(AccountError.NotFound, "This login is not linked");
        var settings = login.Value;
        var staysOpen = (account.PasswordHash != null && settings.Local.Enabled)
            || (account.Source == AccountSource.Directory && directory.IsEnabled)
            || settings.OAuthSettings.EnabledProviders.Any(p => p.Name != provider && linked.Contains(p.Name));
        if (!staysOpen)
            throw errors.Create(AccountError.NotAllowed, "This is the only way to sign in to this account. Link another login first");
        await ofAccount(accountId).Where(l => l.Provider == provider).ExecuteDeleteAsync(cancelToken);
        await events.RaiseAsync(new AccountEvent(AccountEventKind.LoginUnlinked, accountId) { ActorId = accountId, Provider = provider },
            cancelToken);
        await db.SaveChangesAsync(cancelToken);
        await transaction.CommitAsync(cancelToken);
    }

    // The directory is where the person comes from. Nobody has linked that.
    private IQueryable<AccountLogin> ofAccount(Guid accountId) =>
        db.AccountLogins.Where(l => l.AccountId == accountId && l.Provider != ExternalIdentity.Directory);
}
